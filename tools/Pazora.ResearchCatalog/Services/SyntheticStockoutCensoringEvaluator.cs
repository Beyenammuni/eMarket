using Pazora.ResearchCatalog.Models;

namespace Pazora.ResearchCatalog.Services;

/// <summary>
/// Quantifies how inventory censoring separates realized sales from simulated latent demand.
/// The latent-demand-aware forecast is an oracle diagnostic, not a deployable model.
/// </summary>
public sealed class SyntheticStockoutCensoringEvaluator
{
    public SyntheticStockoutCensoringReport Evaluate(
        SyntheticDemandSimulationDatasetV2 dataset,
        int trainingDays = 7,
        int horizonDays = 7,
        int stepDays = 7)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        Validate(dataset, trainingDays, horizonDays, stepDays);

        var productResults = dataset.Records
            .GroupBy(record => (record.ExternalProductId, record.ExternalVariantId))
            .OrderBy(group => group.Key.ExternalProductId, StringComparer.Ordinal)
            .ThenBy(group => group.Key.ExternalVariantId, StringComparer.Ordinal)
            .Select(group => EvaluateProduct(
                group.OrderBy(record => record.Date).ToArray(),
                trainingDays,
                horizonDays,
                stepDays))
            .ToArray();

        var latentDemand = productResults.Sum(result => result.PublicResult.LatentDemandUnits);
        var realizedSales = productResults.Sum(result => result.PublicResult.RealizedSalesUnits);
        var lostSales = productResults.Sum(result => result.PublicResult.LostSalesUnits);
        var productDays = productResults.Sum(result => result.Days);
        var censoredProductDays = productResults.Sum(result => result.CensoredProductDays);
        var evaluationDays = productResults.Sum(result => result.EvaluationDays);
        var evaluationDemand = productResults.Sum(result => result.EvaluationLatentDemandUnits);
        var observedAbsoluteError = productResults.Sum(result => result.ObservedForecastAbsoluteErrorUnits);
        var oracleAbsoluteError = productResults.Sum(result => result.LatentDemandOracleAbsoluteErrorUnits);

        return new SyntheticStockoutCensoringReport(
            IsSynthetic: true,
            Warning: "SYNTHETIC CENSORING EXPERIMENT ONLY. Latent demand and lost sales are simulated ground truth, not observed retailer data.",
            DatasetId: dataset.DatasetId,
            ProductCount: productResults.Length,
            ProductDays: productDays,
            LatentDemandUnits: latentDemand,
            RealizedSalesUnits: realizedSales,
            LostSalesUnits: lostSales,
            CensoredProductDays: censoredProductDays,
            CensoredProductDayPercent: productDays == 0 ? null :
                Math.Round((decimal)censoredProductDays / productDays * 100m, 2),
            LostSalesSharePercent: latentDemand == 0 ? null :
                Math.Round((decimal)lostSales / latentDemand * 100m, 2),
            TrainingDays: trainingDays,
            HorizonDays: horizonDays,
            StepDays: stepDays,
            EvaluationWindows: productResults.FirstOrDefault()?.EvaluationWindows ?? 0,
            EvaluationDays: evaluationDays,
            ObservedSalesForecastDailyMaeAgainstLatentDemand: evaluationDays == 0 ? null :
                Math.Round(observedAbsoluteError / evaluationDays, 2),
            ObservedSalesForecastWapeAgainstLatentDemandPercent: evaluationDemand == 0 ? null :
                Math.Round(observedAbsoluteError / evaluationDemand * 100m, 2),
            LatentDemandOracleForecastDailyMae: evaluationDays == 0 ? null :
                Math.Round(productResults.Sum(result => result.LatentDemandOracleAbsoluteErrorUnits) / evaluationDays, 2),
            LatentDemandOracleForecastWapePercent: evaluationDemand == 0 ? null :
                Math.Round(oracleAbsoluteError / evaluationDemand * 100m, 2),
            Products: productResults.Select(result => result.PublicResult).ToArray());
    }

    private static ProductEvaluation EvaluateProduct(
        IReadOnlyList<SyntheticDemandSimulationRecordV2> records,
        int trainingDays,
        int horizonDays,
        int stepDays)
    {
        var observedAbsoluteError = 0m;
        var oracleAbsoluteError = 0m;
        var evaluationDemand = 0m;
        var evaluationDays = 0;
        var windows = 0;

        var firstForecastIndex = trainingDays;
        for (var forecastStart = firstForecastIndex;
             forecastStart + horizonDays <= records.Count;
             forecastStart += stepDays)
        {
            var observedTrainingUnits = records
                .Skip(forecastStart - trainingDays)
                .Take(trainingDays)
                .Sum(record => record.RealizedSalesQuantity);
            var latentTrainingUnits = records
                .Skip(forecastStart - trainingDays)
                .Take(trainingDays)
                .Sum(record => record.LatentDemandQuantity);

            var observedDailyForecast = (decimal)observedTrainingUnits / trainingDays;
            var latentDailyForecast = (decimal)latentTrainingUnits / trainingDays;

            for (var offset = 0; offset < horizonDays; offset++)
            {
                var actualLatentDemand = records[forecastStart + offset].LatentDemandQuantity;
                observedAbsoluteError += Math.Abs(observedDailyForecast - actualLatentDemand);
                oracleAbsoluteError += Math.Abs(latentDailyForecast - actualLatentDemand);
                evaluationDemand += actualLatentDemand;
                evaluationDays++;
            }

            windows++;
        }

        var latentDemand = records.Sum(record => record.LatentDemandQuantity);
        var realizedSales = records.Sum(record => record.RealizedSalesQuantity);
        var lostSales = records.Sum(record => record.LostSalesQuantity);
        var censoredDays = records.Count(record => record.LostSalesQuantity > 0);
        var productDays = records.Count;

        var publicResult = new SyntheticStockoutCensoringProductResult(
            records[0].ExternalProductId,
            records[0].ExternalVariantId,
            records[0].ProductName,
            records[0].VariantName,
            productDays,
            latentDemand,
            realizedSales,
            lostSales,
            censoredDays,
            productDays == 0 ? null : Math.Round((decimal)censoredDays / productDays * 100m, 2),
            latentDemand == 0 ? null : Math.Round((decimal)lostSales / latentDemand * 100m, 2),
            windows,
            evaluationDays == 0 ? null : Math.Round(observedAbsoluteError / evaluationDays, 2),
            evaluationDemand == 0 ? null : Math.Round(observedAbsoluteError / evaluationDemand * 100m, 2),
            evaluationDays == 0 ? null : Math.Round(oracleAbsoluteError / evaluationDays, 2),
            evaluationDemand == 0 ? null : Math.Round(oracleAbsoluteError / evaluationDemand * 100m, 2));

        return new ProductEvaluation(
            publicResult,
            productDays,
            censoredDays,
            evaluationDays,
            evaluationDemand,
            observedAbsoluteError,
            oracleAbsoluteError,
            windows);
    }

    private static void Validate(
        SyntheticDemandSimulationDatasetV2 dataset,
        int trainingDays,
        int horizonDays,
        int stepDays)
    {
        if (!dataset.IsSynthetic ||
            dataset.DatasetType != "SyntheticDemandInventorySimulation" ||
            dataset.SchemaVersion != 2)
            throw new ArgumentException("Only explicitly synthetic demand simulation v2 datasets are accepted.", nameof(dataset));
        if (string.IsNullOrWhiteSpace(dataset.DatasetId))
            throw new ArgumentException("Dataset ID is required.", nameof(dataset));
        if (dataset.Records.Count == 0)
            throw new ArgumentException("The simulation dataset contains no records.", nameof(dataset));
        if (trainingDays is < 1 or > 90)
            throw new ArgumentOutOfRangeException(nameof(trainingDays));
        if (horizonDays is < 1 or > 90)
            throw new ArgumentOutOfRangeException(nameof(horizonDays));
        if (stepDays is < 1 or > 90)
            throw new ArgumentOutOfRangeException(nameof(stepDays));

        var expectedDays = dataset.ToDate.DayNumber - dataset.FromDate.DayNumber + 1;
        if (expectedDays < trainingDays + horizonDays)
            throw new ArgumentException("The dataset must contain at least one complete training and evaluation window.", nameof(dataset));

        foreach (var product in dataset.Records.GroupBy(record => (record.ExternalProductId, record.ExternalVariantId)))
        {
            if (string.IsNullOrWhiteSpace(product.Key.ExternalProductId))
                throw new ArgumentException("Every simulated product requires an external product ID.", nameof(dataset));

            var ordered = product.OrderBy(record => record.Date).ToArray();
            if (ordered.Length != expectedDays ||
                ordered[0].Date != dataset.FromDate ||
                ordered[^1].Date != dataset.ToDate)
                throw new ArgumentException("Every product/variant must contain one contiguous record for every dataset date.", nameof(dataset));

            if (ordered.Select(record => record.Date).Distinct().Count() != ordered.Length)
                throw new ArgumentException("Duplicate product/variant dates are not allowed.", nameof(dataset));

            foreach (var record in ordered)
            {
                if (record.LatentDemandQuantity < 0 ||
                    record.OpeningInventoryQuantity < 0 ||
                    record.ReplenishmentQuantity < 0 ||
                    record.AvailableInventoryQuantity < 0 ||
                    record.RealizedSalesQuantity < 0 ||
                    record.LostSalesQuantity < 0 ||
                    record.ClosingInventoryQuantity < 0 ||
                    record.RealizedSalesQuantity > record.AvailableInventoryQuantity ||
                    record.AvailableInventoryQuantity != record.OpeningInventoryQuantity + record.ReplenishmentQuantity ||
                    record.LostSalesQuantity != record.LatentDemandQuantity - record.RealizedSalesQuantity ||
                    record.ClosingInventoryQuantity != record.AvailableInventoryQuantity - record.RealizedSalesQuantity)
                    throw new ArgumentException("Synthetic demand and inventory quantities do not reconcile.", nameof(dataset));
            }
        }
    }

    private sealed record ProductEvaluation(
        SyntheticStockoutCensoringProductResult PublicResult,
        int Days,
        int CensoredProductDays,
        int EvaluationDays,
        decimal EvaluationLatentDemandUnits,
        decimal ObservedForecastAbsoluteErrorUnits,
        decimal LatentDemandOracleAbsoluteErrorUnits,
        int EvaluationWindows);
}

public sealed record SyntheticStockoutCensoringReport(
    bool IsSynthetic,
    string Warning,
    string DatasetId,
    int ProductCount,
    int ProductDays,
    int LatentDemandUnits,
    int RealizedSalesUnits,
    int LostSalesUnits,
    int CensoredProductDays,
    decimal? CensoredProductDayPercent,
    decimal? LostSalesSharePercent,
    int TrainingDays,
    int HorizonDays,
    int StepDays,
    int EvaluationWindows,
    int EvaluationDays,
    decimal? ObservedSalesForecastDailyMaeAgainstLatentDemand,
    decimal? ObservedSalesForecastWapeAgainstLatentDemandPercent,
    decimal? LatentDemandOracleForecastDailyMae,
    decimal? LatentDemandOracleForecastWapePercent,
    IReadOnlyList<SyntheticStockoutCensoringProductResult> Products);

public sealed record SyntheticStockoutCensoringProductResult(
    string ExternalProductId,
    string? ExternalVariantId,
    string ProductName,
    string? VariantName,
    int Days,
    int LatentDemandUnits,
    int RealizedSalesUnits,
    int LostSalesUnits,
    int CensoredProductDays,
    decimal? CensoredProductDayPercent,
    decimal? LostSalesSharePercent,
    int EvaluationWindows,
    decimal? ObservedSalesForecastDailyMaeAgainstLatentDemand,
    decimal? ObservedSalesForecastWapeAgainstLatentDemandPercent,
    decimal? LatentDemandOracleForecastDailyMae,
    decimal? LatentDemandOracleForecastWapePercent);
