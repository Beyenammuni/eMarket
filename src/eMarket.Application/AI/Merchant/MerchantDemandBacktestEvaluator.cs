namespace eMarket.Application.AI.Merchant;

public static class MerchantDemandBacktestEvaluator
{
    public static MerchantDemandBacktestReport Evaluate(
        IReadOnlyList<MerchantProductDailySales> productDailySales,
        DateTime fromUtc,
        DateTime toUtc,
        int trainingDays = 7,
        int horizonDays = 7,
        int stepDays = 7)
    {
        ArgumentNullException.ThrowIfNull(productDailySales);

        if (fromUtc.Kind != DateTimeKind.Utc ||
            toUtc.Kind != DateTimeKind.Utc ||
            fromUtc >= toUtc ||
            fromUtc.TimeOfDay != TimeSpan.Zero ||
            toUtc.TimeOfDay != TimeSpan.Zero)
        {
            throw new ArgumentException(
                "Backtesting requires a valid UTC period aligned to calendar-day boundaries.");
        }

        if (trainingDays is < 1 or > 90)
            throw new ArgumentOutOfRangeException(nameof(trainingDays));
        if (horizonDays is < 1 or > 90)
            throw new ArgumentOutOfRangeException(nameof(horizonDays));
        if (stepDays is < 1 or > 90)
            throw new ArgumentOutOfRangeException(nameof(stepDays));

        var totalDays = (toUtc.Date - fromUtc.Date).Days;
        if (totalDays < trainingDays + horizonDays)
        {
            throw new ArgumentException(
                "The reporting period must contain at least one complete training and evaluation window.");
        }

        if (productDailySales.Any(item =>
                item.ProductId == Guid.Empty ||
                string.IsNullOrWhiteSpace(item.ProductName) ||
                item.UnitsSold < 0 ||
                item.Date.Date < fromUtc.Date ||
                item.Date.Date >= toUtc.Date))
        {
            throw new MerchantAnalyticsDataException(
                "Backtest facts contain an invalid product identity, negative units, or a date outside the reporting period.");
        }

        var windows = new List<MerchantDemandBacktestWindow>();
        var forecastStart = fromUtc.Date.AddDays(trainingDays);

        while (forecastStart.AddDays(horizonDays) <= toUtc.Date)
        {
            windows.Add(new MerchantDemandBacktestWindow(
                forecastStart.AddDays(-trainingDays),
                forecastStart,
                forecastStart.AddDays(horizonDays)));
            forecastStart = forecastStart.AddDays(stepDays);
        }

        if (windows.Count == 0)
            throw new ArgumentException("No complete chronological backtest windows are available.");

        var productResults = productDailySales
            .GroupBy(item => item.ProductId)
            .Select(product =>
            {
                var dailyUnits = product
                    .GroupBy(item => item.Date.Date)
                    .ToDictionary(
                        day => day.Key,
                        day => day.Sum(item => item.UnitsSold));

                var errors = new List<decimal>();
                var baselineErrors = new List<decimal>();
                decimal totalActual = 0m;
                decimal totalForecast = 0m;
                decimal totalBaselineForecast = 0m;
                decimal totalAbsoluteError = 0m;
                decimal totalBaselineAbsoluteError = 0m;

                foreach (var window in windows)
                {
                    var trainingTotal = Enumerable.Range(0, trainingDays)
                        .Sum(offset => dailyUnits.GetValueOrDefault(
                            window.TrainingStartUtc.AddDays(offset)));
                    var averageDailyDemand = (decimal)trainingTotal / trainingDays;
                    var forecast = Math.Round(averageDailyDemand * horizonDays, 2);

                    var lastTrainingDay = window.ForecastStartUtc.AddDays(-1);
                    var lastDayUnits = dailyUnits.GetValueOrDefault(lastTrainingDay);
                    var naiveForecast = (decimal)lastDayUnits * horizonDays;

                    var actual = Enumerable.Range(0, horizonDays)
                        .Sum(offset => dailyUnits.GetValueOrDefault(
                            window.ForecastStartUtc.AddDays(offset)));

                    var absoluteError = Math.Abs(forecast - actual);
                    var baselineAbsoluteError = Math.Abs(naiveForecast - actual);

                    errors.Add(absoluteError);
                    baselineErrors.Add(baselineAbsoluteError);
                    totalActual += actual;
                    totalForecast += forecast;
                    totalBaselineForecast += naiveForecast;
                    totalAbsoluteError += absoluteError;
                    totalBaselineAbsoluteError += baselineAbsoluteError;
                }

                var windowsCount = windows.Count;
                var name = product
                    .OrderBy(item => item.Date)
                    .Last()
                    .ProductName;

                return new MerchantProductDemandBacktestResult(
                    product.Key,
                    name,
                    windowsCount,
                    totalForecast,
                    totalActual,
                    Math.Round(errors.Average(), 2),
                    CalculateWape(totalAbsoluteError, totalActual),
                    totalBaselineForecast,
                    Math.Round(baselineErrors.Average(), 2),
                    CalculateWape(totalBaselineAbsoluteError, totalActual));
            })
            .OrderByDescending(item => item.ActualUnits)
            .ThenBy(item => item.ProductName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var allEvaluations = productResults.Sum(item => item.EvaluationWindows);
        var actualUnits = productResults.Sum(item => item.ActualUnits);
        var forecastUnits = productResults.Sum(item => item.ForecastUnits);
        var baselineUnits = productResults.Sum(item => item.NaiveBaselineUnits);
        var absoluteErrorTotal = productResults.Sum(item =>
            item.WapePercent.HasValue
                ? Math.Abs(item.ForecastUnits - item.ActualUnits)
                : 0m);

        // Aggregate WAPE is computed from per-window absolute errors, not the
        // absolute difference between grand totals. Recalculate it directly.
        var aggregateAbsoluteError = 0m;
        var aggregateBaselineAbsoluteError = 0m;
        foreach (var product in productDailySales.GroupBy(item => item.ProductId))
        {
            var dailyUnits = product
                .GroupBy(item => item.Date.Date)
                .ToDictionary(day => day.Key, day => day.Sum(item => item.UnitsSold));

            foreach (var window in windows)
            {
                var trainingTotal = Enumerable.Range(0, trainingDays)
                    .Sum(offset => dailyUnits.GetValueOrDefault(
                        window.TrainingStartUtc.AddDays(offset)));
                var forecast = Math.Round((decimal)trainingTotal / trainingDays * horizonDays, 2);
                var baseline = (decimal)dailyUnits.GetValueOrDefault(
                    window.ForecastStartUtc.AddDays(-1)) * horizonDays;
                var actual = Enumerable.Range(0, horizonDays)
                    .Sum(offset => dailyUnits.GetValueOrDefault(
                        window.ForecastStartUtc.AddDays(offset)));

                aggregateAbsoluteError += Math.Abs(forecast - actual);
                aggregateBaselineAbsoluteError += Math.Abs(baseline - actual);
            }
        }

        return new MerchantDemandBacktestReport(
            fromUtc,
            toUtc,
            trainingDays,
            horizonDays,
            stepDays,
            windows.Count,
            productResults.Length,
            allEvaluations,
            forecastUnits,
            actualUnits,
            allEvaluations == 0 ? 0m : Math.Round(
                productResults.Sum(item => item.MeanAbsoluteError * item.EvaluationWindows) /
                allEvaluations, 2),
            CalculateWape(aggregateAbsoluteError, actualUnits),
            baselineUnits,
            CalculateWape(aggregateBaselineAbsoluteError, actualUnits),
            productResults,
            "Days without product sales rows are treated as zero demand. Historical stockout-censored demand is not available in this source and is not corrected.",
            false);
    }

    private static decimal? CalculateWape(decimal absoluteError, decimal actual)
    {
        return actual == 0m
            ? null
            : Math.Round(absoluteError / actual * 100m, 2);
    }
}

public sealed record MerchantDemandBacktestWindow(
    DateTime TrainingStartUtc,
    DateTime ForecastStartUtc,
    DateTime ForecastEndUtc);

public sealed record MerchantProductDemandBacktestResult(
    Guid ProductId,
    string ProductName,
    int EvaluationWindows,
    decimal ForecastUnits,
    decimal ActualUnits,
    decimal MeanAbsoluteError,
    decimal? WapePercent,
    decimal NaiveBaselineUnits,
    decimal NaiveBaselineMae,
    decimal? NaiveBaselineWapePercent);

public sealed record MerchantDemandBacktestReport(
    DateTime FromUtc,
    DateTime ToUtc,
    int TrainingDays,
    int HorizonDays,
    int StepDays,
    int EvaluationWindows,
    int ProductsEvaluated,
    int ProductWindowEvaluations,
    decimal ForecastUnits,
    decimal ActualUnits,
    decimal MeanAbsoluteError,
    decimal? WapePercent,
    decimal NaiveBaselineUnits,
    decimal? NaiveBaselineWapePercent,
    IReadOnlyList<MerchantProductDemandBacktestResult> Products,
    string DataLimitations,
    bool StockoutCensoringEvaluated);
