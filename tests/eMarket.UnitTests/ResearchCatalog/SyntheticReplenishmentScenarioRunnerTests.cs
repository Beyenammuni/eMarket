using Pazora.ResearchCatalog.Models;
using Pazora.ResearchCatalog.Services;

namespace eMarket.UnitTests.ResearchCatalog;

public sealed class SyntheticReplenishmentScenarioRunnerTests
{
    [Fact]
    public void Evaluate_compares_no_replenishment_fixed_quantity_and_order_up_to_baselines()
    {
        var dataset = CreateDataset(Enumerable.Repeat(4, 10).ToArray());
        var scenarioSet = new SyntheticReplenishmentScenarioSet
        {
            Name = "policy-baselines",
            Scenarios =
            [
                new()
                {
                    Name = "no-replenishment",
                    Options = new SyntheticReplenishmentReplayOptions
                    {
                        PolicyType = SyntheticReplenishmentPolicyType.NoReplenishment,
                        InitialInventoryUnits = 4,
                        ForecastDailyDemandUnits = 4,
                        LeadTimeDays = 2
                    }
                },
                new()
                {
                    Name = "fixed-order-quantity",
                    Options = new SyntheticReplenishmentReplayOptions
                    {
                        PolicyType = SyntheticReplenishmentPolicyType.FixedOrderQuantity,
                        FixedOrderQuantityUnits = 8,
                        InitialInventoryUnits = 4,
                        ForecastDailyDemandUnits = 4,
                        LeadTimeDays = 2
                    }
                },
                new()
                {
                    Name = "order-up-to",
                    Options = new SyntheticReplenishmentReplayOptions
                    {
                        PolicyType = SyntheticReplenishmentPolicyType.OrderUpToLevel,
                        InitialInventoryUnits = 4,
                        ForecastDailyDemandUnits = 4,
                        LeadTimeDays = 2
                    }
                }
            ]
        };

        var result = new SyntheticReplenishmentScenarioRunner().Evaluate(dataset, scenarioSet);

        Assert.True(result.IsSynthetic);
        Assert.Equal(dataset.DatasetId, result.DatasetId);
        Assert.Equal(3, result.Scenarios.Count);
        Assert.All(result.Scenarios, scenario => Assert.Equal(40, scenario.Result.LatentDemandUnits));
        Assert.Equal(0, result.Scenarios[0].Result.OrdersPlaced);
        Assert.True(result.Scenarios[1].Result.OrdersPlaced > 0);
        Assert.True(result.Scenarios[2].Result.OrdersPlaced > 0);
        Assert.Equal(0, result.Scenarios[0].Result.UnitsOrdered);
    }

    [Fact]
    public void Evaluate_replays_lead_time_stock_demand_and_capacity_sensitivity_on_same_dataset()
    {
        var dataset = CreateDataset(Enumerable.Repeat(4, 14).ToArray());
        var common = new SyntheticReplenishmentReplayOptions
        {
            ForecastDailyDemandUnits = 4,
            LeadTimeDays = 2,
            ReviewPeriodDays = 1,
            InitialInventoryUnits = 4,
            SupplierCapacityPerOrderUnits = 100
        };
        var scenarioSet = new SyntheticReplenishmentScenarioSet
        {
            Name = "sensitivity",
            Scenarios =
            [
                new() { Name = "base", Options = common },
                new() { Name = "long-lead", Options = common with { LeadTimeDays = 5 } },
                new() { Name = "more-stock", Options = common with { InitialInventoryUnits = 12 } },
                new() { Name = "demand-surge", Options = common with { DemandMultiplier = 1.25 } },
                new() { Name = "capacity-limited", Options = common with { SupplierCapacityPerOrderUnits = 3 } }
            ]
        };

        var result = new SyntheticReplenishmentScenarioRunner().Evaluate(dataset, scenarioSet);

        Assert.Equal(5, result.Scenarios.Count);
        Assert.All(result.Scenarios, scenario => Assert.Equal(14, scenario.Result.DaysSimulated));
        Assert.True(result.Scenarios[1].Result.LostSalesUnits >= result.Scenarios[0].Result.LostSalesUnits);
        Assert.True(result.Scenarios[2].Result.LostSalesUnits <= result.Scenarios[0].Result.LostSalesUnits);
        Assert.True(result.Scenarios[3].Result.LatentDemandUnits > result.Scenarios[0].Result.LatentDemandUnits);
        Assert.True(result.Scenarios[4].Result.SupplierCapacityShortfallUnits > 0);
    }

    [Fact]
    public void Evaluate_rejects_duplicate_scenario_names()
    {
        var dataset = CreateDataset([1, 1]);
        var duplicate = new SyntheticReplenishmentScenarioSet
        {
            Name = "duplicate",
            Scenarios =
            [
                new() { Name = "same", Options = new SyntheticReplenishmentReplayOptions() },
                new() { Name = "SAME", Options = new SyntheticReplenishmentReplayOptions() }
            ]
        };

        Assert.Throws<ArgumentException>(() =>
            new SyntheticReplenishmentScenarioRunner().Evaluate(dataset, duplicate));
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
            DatasetId = "synthetic-scenario-test",
            DatasetType = "SyntheticDemandInventorySimulation",
            SchemaVersion = 2,
            IsSynthetic = true,
            Provenance = "Unit test synthetic data",
            Warning = "SYNTHETIC SCENARIO ONLY",
            SourceSnapshotId = "test-snapshot",
            RandomSeed = 42,
            RandomAlgorithm = "test",
            FromDate = start,
            ToDate = start.AddDays(demands.Count - 1),
            GeneratedAtUtc = DateTimeOffset.UnixEpoch,
            Parameters = new SyntheticDemandSimulationOptions(),
            Records = records
        };
    }
}
