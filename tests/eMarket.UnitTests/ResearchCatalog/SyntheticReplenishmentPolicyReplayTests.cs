using Pazora.ResearchCatalog.Models;
using Pazora.ResearchCatalog.Services;

namespace eMarket.UnitTests.ResearchCatalog;

public sealed class SyntheticReplenishmentPolicyReplayTests
{
    [Fact]
    public void Evaluate_uses_supplier_lead_time_and_never_fulfills_demand_before_receipt()
    {
        var dataset = CreateDataset([4, 4, 4, 4, 4]);
        var options = new SyntheticReplenishmentReplayOptions
        {
            ForecastDailyDemandUnits = 4,
            LeadTimeDays = 2,
            ReviewPeriodDays = 1,
            InitialInventoryUnits = 4,
            SafetyStockUnits = 0,
            SupplierCapacityPerOrderUnits = 100,
            HoldingCostPerUnitPerDay = 0.1m
        };

        var result = new SyntheticReplenishmentPolicyReplay().Evaluate(dataset, options);

        Assert.True(result.IsSynthetic);
        Assert.Equal(1, result.ProductCount);
        Assert.Equal(5, result.DaysSimulated);
        Assert.Equal(20, result.LatentDemandUnits);
        Assert.Equal(16, result.FulfilledUnits);
        Assert.Equal(4, result.LostSalesUnits);
        Assert.Equal(80m, result.FillRatePercent);
        Assert.Equal(1, result.StockoutDays);
        Assert.Equal(4, result.OrdersPlaced);
        Assert.Equal(20, result.UnitsOrdered);
        Assert.Equal(0, result.SupplierCapacityShortfallUnits);
        Assert.Equal(8, result.OutstandingPipelineUnits);
    }

    [Fact]
    public void Evaluate_reports_supplier_capacity_shortfall_separately_from_lost_sales()
    {
        var dataset = CreateDataset([5, 5, 5]);
        var options = new SyntheticReplenishmentReplayOptions
        {
            ForecastDailyDemandUnits = 10,
            LeadTimeDays = 2,
            ReviewPeriodDays = 1,
            InitialInventoryUnits = 0,
            SupplierCapacityPerOrderUnits = 3,
            HoldingCostPerUnitPerDay = 0
        };

        var result = new SyntheticReplenishmentPolicyReplay().Evaluate(dataset, options);

        Assert.True(result.SupplierCapacityShortfallUnits > 0);
        Assert.True(result.LostSalesUnits > 0);
        Assert.True(result.SupplierCapacityShortfallUnits != result.LostSalesUnits);
    }

    [Fact]
    public void Evaluate_places_orders_only_on_configured_review_days()
    {
        var dataset = CreateDataset([5, 5, 5, 5, 5, 5, 5]);
        var options = new SyntheticReplenishmentReplayOptions
        {
            ForecastDailyDemandUnits = 5,
            LeadTimeDays = 1,
            ReviewPeriodDays = 3,
            InitialInventoryUnits = 0,
            SupplierCapacityPerOrderUnits = 100,
            HoldingCostPerUnitPerDay = 0
        };

        var result = new SyntheticReplenishmentPolicyReplay().Evaluate(dataset, options);

        Assert.Equal(2, result.OrdersPlaced);
        Assert.Equal(15, result.LostSalesUnits);
        Assert.Equal(20, result.OutstandingPipelineUnits);
    }

    [Fact]
    public void Evaluate_demand_multiplier_changes_environment_demand_not_policy_forecast()
    {
        var dataset = CreateDataset([2, 2, 2]);
        var options = new SyntheticReplenishmentReplayOptions
        {
            ForecastDailyDemandUnits = 2,
            LeadTimeDays = 1,
            ReviewPeriodDays = 1,
            InitialInventoryUnits = 10,
            DemandMultiplier = 2
        };

        var result = new SyntheticReplenishmentPolicyReplay().Evaluate(dataset, options);

        Assert.Equal(12, result.LatentDemandUnits);
        Assert.Equal(2, result.Options.ForecastDailyDemandUnits);
        Assert.Equal(2, result.Options.DemandMultiplier);
    }

    [Fact]
    public void Evaluate_reports_portfolio_average_inventory_as_sum_of_product_averages()
    {
        var oneProduct = CreateDataset([4, 4, 4, 4]);
        var secondProduct = oneProduct.Records
            .Select(record => record with
            {
                ExternalProductId = "sku-2",
                ProductName = "Second item"
            });
        var dataset = oneProduct with
        {
            Records = oneProduct.Records.Concat(secondProduct).ToArray()
        };
        var options = new SyntheticReplenishmentReplayOptions
        {
            ForecastDailyDemandUnits = 4,
            LeadTimeDays = 2,
            ReviewPeriodDays = 1,
            InitialInventoryUnits = 4,
            SupplierCapacityPerOrderUnits = 100
        };

        var result = new SyntheticReplenishmentPolicyReplay().Evaluate(dataset, options);

        Assert.Equal(2, result.ProductCount);
        Assert.Equal(
            result.Products.Sum(product => product.AverageOnHandInventoryUnits),
            result.AverageOnHandInventoryUnits);
    }

    [Fact]
    public void Evaluate_rejects_non_synthetic_datasets()
    {
        var dataset = CreateDataset([1]) with { IsSynthetic = false };

        Assert.Throws<ArgumentException>(() =>
            new SyntheticReplenishmentPolicyReplay().Evaluate(dataset, new SyntheticReplenishmentReplayOptions()));
    }

    [Fact]
    public void Evaluate_rejects_missing_product_days_instead_of_imputing_zero()
    {
        var dataset = CreateDataset([1, 1, 1]);
        var incomplete = dataset with { Records = [dataset.Records[0], dataset.Records[2]] };

        Assert.Throws<ArgumentException>(() =>
            new SyntheticReplenishmentPolicyReplay().Evaluate(incomplete, new SyntheticReplenishmentReplayOptions()));
    }

    private static SyntheticDemandSimulationDatasetV2 CreateDataset(IReadOnlyList<int> demands)
    {
        var start = new DateOnly(2026, 1, 1);
        var records = demands.Select((demand, index) => new SyntheticDemandSimulationRecordV2
        {
            Date = start.AddDays(index),
            ExternalProductId = "sku-1",
            ProductName = "Test item",
            CategoryPath = "Test",
            LatentDemandQuantity = demand,
            OpeningInventoryQuantity = 0,
            ReplenishmentQuantity = 0,
            AvailableInventoryQuantity = 0,
            RealizedSalesQuantity = 0,
            LostSalesQuantity = demand,
            ClosingInventoryQuantity = 0,
            BaseUnitPrice = 10,
            UnitPrice = 10,
            IsPromotion = false,
            Revenue = 0,
            CurrencyCode = "TRY"
        }).ToArray();

        return new SyntheticDemandSimulationDatasetV2
        {
            DatasetId = "synthetic-test-dataset",
            DatasetType = "SyntheticDemandInventorySimulation",
            SchemaVersion = 2,
            IsSynthetic = true,
            Provenance = "Unit test synthetic data",
            Warning = "SYNTHETIC SCENARIO ONLY",
            SourceSnapshotId = "test-snapshot",
            RandomSeed = 1,
            RandomAlgorithm = "test",
            FromDate = start,
            ToDate = start.AddDays(demands.Count - 1),
            GeneratedAtUtc = DateTimeOffset.UnixEpoch,
            Parameters = new SyntheticDemandSimulationOptions(),
            Records = records
        };
    }
}
