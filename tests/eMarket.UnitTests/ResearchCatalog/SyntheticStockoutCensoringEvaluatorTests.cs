using Pazora.ResearchCatalog.Models;
using Pazora.ResearchCatalog.Services;

namespace eMarket.UnitTests.ResearchCatalog;

public sealed class SyntheticStockoutCensoringEvaluatorTests
{
    [Fact]
    public void Evaluate_quantifies_lost_sales_and_forecast_bias_from_stockout_censoring()
    {
        var dataset = CreateDataset();

        var result = new SyntheticStockoutCensoringEvaluator().Evaluate(dataset);

        Assert.True(result.IsSynthetic);
        Assert.Equal(1, result.ProductCount);
        Assert.Equal(21, result.ProductDays);
        Assert.Equal(105, result.LatentDemandUnits);
        Assert.Equal(72, result.RealizedSalesUnits);
        Assert.Equal(33, result.LostSalesUnits);
        Assert.Equal(7, result.CensoredProductDays);
        Assert.Equal(33.33m, result.CensoredProductDayPercent);
        Assert.Equal(31.43m, result.LostSalesSharePercent);
        Assert.Equal(2, result.EvaluationWindows);
        Assert.Equal(14, result.EvaluationDays);
        Assert.Equal(47.14m, result.ObservedSalesForecastWapeAgainstLatentDemandPercent);
        Assert.Equal(0m, result.LatentDemandOracleForecastWapePercent);
        Assert.True(
            result.ObservedSalesForecastWapeAgainstLatentDemandPercent >
            result.LatentDemandOracleForecastWapePercent);
    }

    [Fact]
    public void Evaluate_rejects_non_synthetic_datasets()
    {
        var dataset = CreateDataset() with { IsSynthetic = false };

        Assert.Throws<ArgumentException>(() =>
            new SyntheticStockoutCensoringEvaluator().Evaluate(dataset));
    }

    [Fact]
    public void Evaluate_rejects_missing_product_days()
    {
        var dataset = CreateDataset();
        var incomplete = dataset with
        {
            Records = dataset.Records.Where(record => record.Date != dataset.FromDate.AddDays(4)).ToArray()
        };

        Assert.Throws<ArgumentException>(() =>
            new SyntheticStockoutCensoringEvaluator().Evaluate(incomplete));
    }

    private static SyntheticDemandSimulationDatasetV2 CreateDataset()
    {
        var start = new DateOnly(2026, 1, 1);
        var records = new List<SyntheticDemandSimulationRecordV2>();
        var openingInventory = 2;

        for (var day = 0; day < 21; day++)
        {
            var replenishment = day >= 7 ? 5 : 0;
            if (day >= 7)
                openingInventory = 0;

            var available = openingInventory + replenishment;
            const int latentDemand = 5;
            var realized = Math.Min(latentDemand, available);
            var lost = latentDemand - realized;
            var closing = available - realized;

            records.Add(new SyntheticDemandSimulationRecordV2
            {
                Date = start.AddDays(day),
                ExternalProductId = "milk-1l",
                ProductName = "Milk 1L",
                CategoryPath = "Dairy",
                LatentDemandQuantity = latentDemand,
                OpeningInventoryQuantity = openingInventory,
                ReplenishmentQuantity = replenishment,
                AvailableInventoryQuantity = available,
                RealizedSalesQuantity = realized,
                LostSalesQuantity = lost,
                ClosingInventoryQuantity = closing,
                BaseUnitPrice = 35m,
                UnitPrice = 35m,
                IsPromotion = false,
                Revenue = realized * 35m,
                CurrencyCode = "TRY"
            });

            openingInventory = closing;
        }

        return new SyntheticDemandSimulationDatasetV2
        {
            DatasetId = "stockout-censoring-test",
            DatasetType = "SyntheticDemandInventorySimulation",
            SchemaVersion = 2,
            IsSynthetic = true,
            Provenance = "Unit test synthetic data",
            Warning = "SYNTHETIC SCENARIO ONLY",
            SourceSnapshotId = "test-snapshot",
            RandomSeed = 42,
            RandomAlgorithm = "test",
            FromDate = start,
            ToDate = start.AddDays(20),
            GeneratedAtUtc = DateTimeOffset.UnixEpoch,
            Parameters = new SyntheticDemandSimulationOptions(),
            Records = records
        };
    }
}
