using eMarket.Application.Common.IRepositories;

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

        // Seasonal naive needs a complete prior seven-day training cycle.
        // For shorter training windows, its metrics are explicitly unavailable.
        var seasonalBaselineAvailable = trainingDays >= 7;

        decimal aggregateAbsoluteError = 0m;
        decimal aggregateBaselineAbsoluteError = 0m;
        decimal aggregateDailyAbsoluteError = 0m;
        decimal aggregateBaselineDailyAbsoluteError = 0m;
        decimal aggregateSeasonalAbsoluteError = 0m;
        decimal aggregateSeasonalDailyAbsoluteError = 0m;
        var aggregateSeasonalForecastUnits = 0m;
        var dailyEvaluationCount = 0;

        var productResults = productDailySales
            .GroupBy(item => item.ProductId)
            .Select(product =>
            {
                var dailyUnits = product
                    .GroupBy(item => item.Date.Date)
                    .ToDictionary(day => day.Key, day => day.Sum(item => item.UnitsSold));

                var errors = new List<decimal>();
                var baselineErrors = new List<decimal>();
                var seasonalErrors = new List<decimal>();
                var dailyErrors = new List<decimal>();
                var baselineDailyErrors = new List<decimal>();
                var seasonalDailyErrors = new List<decimal>();
                var calibrationResiduals = new List<(DateTime Date, decimal Residual)>();
                var intervalCoveredDays = 0;
                var intervalEvaluationDays = 0;
                var intervalWidthTotal = 0m;
                decimal totalActual = 0m;
                decimal totalForecast = 0m;
                decimal totalBaselineForecast = 0m;
                decimal totalSeasonalForecast = 0m;
                decimal totalAbsoluteError = 0m;
                decimal totalBaselineAbsoluteError = 0m;
                decimal totalSeasonalAbsoluteError = 0m;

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

                    var actual = 0m;
                    var seasonalForecast = 0m;
                    var windowResiduals = new List<(DateTime Date, decimal Residual)>();
                    var calibration = calibrationResiduals
                        .Where(item => item.Date < window.ForecastStartUtc)
                        .Select(item => item.Residual)
                        .OrderBy(value => value)
                        .ToArray();
                    var intervalAvailable = calibration.Length >= 7;
                    var lowerResidual = intervalAvailable ? Quantile(calibration, 0.10m) : 0m;
                    var upperResidual = intervalAvailable ? Quantile(calibration, 0.90m) : 0m;

                    for (var offset = 0; offset < horizonDays; offset++)
                    {
                        var evaluationDay = window.ForecastStartUtc.AddDays(offset);
                        var actualDailyUnits = dailyUnits.GetValueOrDefault(evaluationDay);
                        actual += actualDailyUnits;

                        var dailyError = Math.Abs(averageDailyDemand - actualDailyUnits);
                        var baselineDailyError = Math.Abs(lastDayUnits - actualDailyUnits);
                        windowResiduals.Add((evaluationDay, actualDailyUnits - averageDailyDemand));

                        if (intervalAvailable)
                        {
                            var lowerBound = Math.Max(0m, averageDailyDemand + lowerResidual);
                            var upperBound = Math.Max(lowerBound, averageDailyDemand + upperResidual);
                            if (actualDailyUnits >= lowerBound && actualDailyUnits <= upperBound)
                                intervalCoveredDays++;
                            intervalWidthTotal += upperBound - lowerBound;
                            intervalEvaluationDays++;
                        }
                        dailyErrors.Add(dailyError);
                        baselineDailyErrors.Add(baselineDailyError);
                        aggregateDailyAbsoluteError += dailyError;
                        aggregateBaselineDailyAbsoluteError += baselineDailyError;

                        if (seasonalBaselineAvailable)
                        {
                            // Repeat the last complete training week for horizons longer than seven days.
                            // Never read actual values from an earlier day in the evaluation window.
                            var seasonalTrainingDay = window.ForecastStartUtc.AddDays((offset % 7) - 7);
                            var priorWeekUnits = dailyUnits.GetValueOrDefault(seasonalTrainingDay);
                            seasonalForecast += priorWeekUnits;
                            var seasonalDailyError = Math.Abs(priorWeekUnits - actualDailyUnits);
                            seasonalDailyErrors.Add(seasonalDailyError);
                            aggregateSeasonalDailyAbsoluteError += seasonalDailyError;
                        }
                    }

                    // Only completed, earlier evaluation windows can calibrate a later interval.
                    // Current-window actuals are added after the entire window to avoid look-ahead.
                    var calibratedDates = calibrationResiduals.Select(item => item.Date).ToHashSet();
                    foreach (var residual in windowResiduals)
                    {
                        if (calibratedDates.Add(residual.Date))
                            calibrationResiduals.Add(residual);
                    }

                    var absoluteError = Math.Abs(forecast - actual);
                    var baselineAbsoluteError = Math.Abs(naiveForecast - actual);

                    errors.Add(absoluteError);
                    baselineErrors.Add(baselineAbsoluteError);
                    totalActual += actual;
                    totalForecast += forecast;
                    totalBaselineForecast += naiveForecast;
                    totalAbsoluteError += absoluteError;
                    totalBaselineAbsoluteError += baselineAbsoluteError;
                    aggregateAbsoluteError += absoluteError;
                    aggregateBaselineAbsoluteError += baselineAbsoluteError;

                    if (seasonalBaselineAvailable)
                    {
                        var seasonalAbsoluteError = Math.Abs(seasonalForecast - actual);
                        seasonalErrors.Add(seasonalAbsoluteError);
                        totalSeasonalForecast += seasonalForecast;
                        totalSeasonalAbsoluteError += seasonalAbsoluteError;
                        aggregateSeasonalForecastUnits += seasonalForecast;
                        aggregateSeasonalAbsoluteError += seasonalAbsoluteError;
                    }

                    dailyEvaluationCount += horizonDays;
                }

                var name = product
                    .OrderBy(item => item.Date)
                    .Last()
                    .ProductName;

                return new MerchantProductDemandBacktestResult(
                    product.Key,
                    name,
                    windows.Count,
                    totalForecast,
                    totalActual,
                    Math.Round(errors.Average(), 2),
                    CalculateWape(totalAbsoluteError, totalActual),
                    totalBaselineForecast,
                    Math.Round(baselineErrors.Average(), 2),
                    CalculateWape(totalBaselineAbsoluteError, totalActual),
                    Math.Round(dailyErrors.Average(), 2),
                    CalculateWape(dailyErrors.Sum(), totalActual),
                    Math.Round(baselineDailyErrors.Average(), 2),
                    CalculateWape(baselineDailyErrors.Sum(), totalActual),
                    seasonalBaselineAvailable ? totalSeasonalForecast : null,
                    seasonalBaselineAvailable ? Math.Round(seasonalErrors.Average(), 2) : null,
                    seasonalBaselineAvailable ? CalculateWape(totalSeasonalAbsoluteError, totalActual) : null,
                    seasonalBaselineAvailable ? Math.Round(seasonalDailyErrors.Average(), 2) : null,
                    seasonalBaselineAvailable ? CalculateWape(seasonalDailyErrors.Sum(), totalActual) : null,
                    intervalEvaluationDays,
                    intervalEvaluationDays == 0 ? null : Math.Round((decimal)intervalCoveredDays / intervalEvaluationDays * 100m, 2),
                    intervalEvaluationDays == 0 ? null : Math.Round(intervalWidthTotal / intervalEvaluationDays, 2));
            })
            .OrderByDescending(item => item.ActualUnits)
            .ThenBy(item => item.ProductName, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var allEvaluations = productResults.Sum(item => item.EvaluationWindows);
        var actualUnits = productResults.Sum(item => item.ActualUnits);
        var forecastUnits = productResults.Sum(item => item.ForecastUnits);
        var baselineUnits = productResults.Sum(item => item.NaiveBaselineUnits);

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
            "This evaluator currently interprets absent product-day rows as zero for descriptive backtest metrics because its input has no observation-completeness marker. Those metrics are not eligible to unlock purchase orders until complete daily observations are independently established. Historical stockout-censored demand is unavailable and is not corrected.",
            false,
            dailyEvaluationCount == 0 ? 0m : Math.Round(aggregateDailyAbsoluteError / dailyEvaluationCount, 2),
            CalculateWape(aggregateDailyAbsoluteError, actualUnits),
            dailyEvaluationCount == 0 ? 0m : Math.Round(aggregateBaselineDailyAbsoluteError / dailyEvaluationCount, 2),
            CalculateWape(aggregateBaselineDailyAbsoluteError, actualUnits),
            seasonalBaselineAvailable,
            seasonalBaselineAvailable ? aggregateSeasonalForecastUnits : null,
            seasonalBaselineAvailable && allEvaluations > 0
                ? Math.Round(aggregateSeasonalAbsoluteError / allEvaluations, 2)
                : null,
            seasonalBaselineAvailable
                ? CalculateWape(aggregateSeasonalAbsoluteError, actualUnits)
                : null,
            seasonalBaselineAvailable && dailyEvaluationCount > 0
                ? Math.Round(aggregateSeasonalDailyAbsoluteError / dailyEvaluationCount, 2)
                : null,
            seasonalBaselineAvailable
                ? CalculateWape(aggregateSeasonalDailyAbsoluteError, actualUnits)
                : null,
            "Expanding-window empirical 10th–90th percentile of prior out-of-sample daily observed-sales residuals; at least 7 prior residuals are required. This is not a latent-demand interval and stockout censoring is not corrected.",
            productResults.Sum(item => item.PredictionInterval80Evaluations),
            productResults.Sum(item => item.PredictionInterval80Evaluations) == 0
                ? null
                : Math.Round((decimal)productResults.Sum(item => item.PredictionInterval80CoveragePercent!.Value * item.PredictionInterval80Evaluations) /
                    productResults.Sum(item => item.PredictionInterval80Evaluations), 2),
            productResults.Sum(item => item.PredictionInterval80Evaluations) == 0
                ? null
                : Math.Round(productResults.Sum(item => item.PredictionInterval80AverageWidthUnits!.Value * item.PredictionInterval80Evaluations) /
                    productResults.Sum(item => item.PredictionInterval80Evaluations), 2));
    }

    private static decimal Quantile(IReadOnlyList<decimal> sortedValues, decimal probability)
    {
        if (sortedValues.Count == 0)
            throw new ArgumentException("At least one calibration residual is required.", nameof(sortedValues));
        if (probability is < 0m or > 1m)
            throw new ArgumentOutOfRangeException(nameof(probability));

        var position = probability * (sortedValues.Count - 1);
        var lowerIndex = (int)Math.Floor(position);
        var upperIndex = (int)Math.Ceiling(position);
        if (lowerIndex == upperIndex)
            return sortedValues[lowerIndex];

        var weight = position - lowerIndex;
        return sortedValues[lowerIndex] +
               (sortedValues[upperIndex] - sortedValues[lowerIndex]) * weight;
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
    decimal? NaiveBaselineWapePercent,
    decimal DailyMeanAbsoluteError,
    decimal? DailyWapePercent,
    decimal NaiveBaselineDailyMeanAbsoluteError,
    decimal? NaiveBaselineDailyWapePercent,
    decimal? SeasonalNaiveBaselineUnits,
    decimal? SeasonalNaiveBaselineMae,
    decimal? SeasonalNaiveBaselineWapePercent,
    decimal? SeasonalNaiveDailyMeanAbsoluteError,
    decimal? SeasonalNaiveDailyWapePercent,
    int PredictionInterval80Evaluations,
    decimal? PredictionInterval80CoveragePercent,
    decimal? PredictionInterval80AverageWidthUnits);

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
    bool StockoutCensoringEvaluated,
    decimal DailyMeanAbsoluteError,
    decimal? DailyWapePercent,
    decimal NaiveBaselineDailyMeanAbsoluteError,
    decimal? NaiveBaselineDailyWapePercent,
    bool SeasonalNaiveBaselineAvailable,
    decimal? SeasonalNaiveBaselineUnits,
    decimal? SeasonalNaiveBaselineMae,
    decimal? SeasonalNaiveBaselineWapePercent,
    decimal? SeasonalNaiveDailyMeanAbsoluteError,
    decimal? SeasonalNaiveDailyWapePercent,
    string PredictionIntervalMethod,
    int PredictionInterval80Evaluations,
    decimal? PredictionInterval80CoveragePercent,
    decimal? PredictionInterval80AverageWidthUnits);
