using Pazora.ResearchCatalog.Models;
using Pazora.ResearchCatalog.Services;

namespace eMarket.UnitTests.ResearchCatalog;

public sealed class SyntheticDemandSimulationGeneratorV2Tests
{
    [Fact]
    public void Generate_v2_is_reproducible_for_same_snapshot_range_options_and_seed()
    {
        var snapshot = new CatalogImportService().Import(CatalogImportServiceTests.CreateImport());
        var options = new SyntheticDemandSimulationOptions
        {
            BaselineDailyDemand = 3.5,
            PromotionProbabilityPerDay = 0.25,
            PromotionDiscountRate = 0.10
        };
        var generator = new SyntheticDemandSimulationGeneratorV2();
        var from = new DateOnly(2026, 1, 1);
        var to = new DateOnly(2026, 1, 14);

        var first = generator.Generate(snapshot, from, to, 4201, options);
        var second = generator.Generate(snapshot, from, to, 4201, options);

        Assert.Equal(first.Records.ToArray(), second.Records.ToArray());
        Assert.Equal(14, first.Records.Count);
        Assert.Equal(first.Parameters, options);
    }

    [Fact]
    public void Generate_v2_enforces_inventory_and_lost_sales_equations()
    {
        var snapshot = new CatalogImportService().Import(CatalogImportServiceTests.CreateImport());
        var options = new SyntheticDemandSimulationOptions
        {
            BaselineDailyDemand = 100,
            InitialInventoryUnits = 0,
            DailyReplenishmentUnits = 2,
            MaximumInventoryUnits = 2,
            AnnualTrendRate = 0,
            AnnualSeasonalityAmplitude = 0,
            WeekdayMultipliers = [1, 1, 1, 1, 1, 1, 1]
        };

        var dataset = new SyntheticDemandSimulationGeneratorV2().Generate(
            snapshot, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 5), 17, options);

        Assert.All(dataset.Records, record =>
        {
            Assert.Equal(record.OpeningInventoryQuantity + record.ReplenishmentQuantity,
                record.AvailableInventoryQuantity);
            Assert.InRange(record.RealizedSalesQuantity, 0, record.AvailableInventoryQuantity);
            Assert.Equal(record.LatentDemandQuantity,
                record.RealizedSalesQuantity + record.LostSalesQuantity);
            Assert.Equal(record.AvailableInventoryQuantity - record.RealizedSalesQuantity,
                record.ClosingInventoryQuantity);
            Assert.Equal(record.UnitPrice * record.RealizedSalesQuantity, record.Revenue);
            Assert.True(record.LatentDemandQuantity >= 0);
            Assert.True(record.LostSalesQuantity >= 0);
        });

        Assert.Equal(0, dataset.Records[0].RealizedSalesQuantity);
        Assert.True(dataset.Records[0].LostSalesQuantity > 0);
        Assert.Equal(2, dataset.Records[1].RealizedSalesQuantity);
    }

    [Fact]
    public void Generate_v2_does_not_treat_point_in_time_catalog_availability_as_historical_inventory()
    {
        var imported = new CatalogImportService().Import(CatalogImportServiceTests.CreateImport());
        var product = imported.Products[0] with
        {
            Variants = [imported.Products[0].Variants[0] with { Availability = CatalogAvailability.OutOfStock }]
        };
        var snapshot = imported with { Products = [product] };
        var options = new SyntheticDemandSimulationOptions
        {
            BaselineDailyDemand = 100,
            InitialInventoryUnits = 5,
            DailyReplenishmentUnits = 0,
            MaximumInventoryUnits = 5,
            AnnualTrendRate = 0,
            AnnualSeasonalityAmplitude = 0,
            WeekdayMultipliers = [1, 1, 1, 1, 1, 1, 1]
        };

        var dataset = new SyntheticDemandSimulationGeneratorV2().Generate(
            snapshot, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1), 11, options);

        Assert.Equal(5, dataset.Records[0].AvailableInventoryQuantity);
        Assert.Equal(CatalogAvailability.OutOfStock, snapshot.Products[0].Variants[0].Availability);
    }

    [Fact]
    public void Generate_v2_applies_configured_product_demand_multiplier()
    {
        var snapshot = new CatalogImportService().Import(CatalogImportServiceTests.CreateImport());
        var options = new SyntheticDemandSimulationOptions
        {
            BaselineDailyDemand = 10,
            ProductDemandMultipliers = new Dictionary<string, double> { ["sku-1"] = 0 },
            InitialInventoryUnits = 10,
            MaximumInventoryUnits = 10,
            DailyReplenishmentUnits = 0
        };

        var dataset = new SyntheticDemandSimulationGeneratorV2().Generate(
            snapshot, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 3), 7, options);

        Assert.All(dataset.Records, record =>
        {
            Assert.Equal(0, record.LatentDemandQuantity);
            Assert.Equal(0, record.RealizedSalesQuantity);
        });
    }

    [Fact]
    public void Generate_v2_records_simulated_promotions_and_discounted_revenue()
    {
        var snapshot = new CatalogImportService().Import(CatalogImportServiceTests.CreateImport());
        var options = new SyntheticDemandSimulationOptions
        {
            BaselineDailyDemand = 1,
            PromotionProbabilityPerDay = 1,
            PromotionDiscountRate = 0.20,
            PromotionPriceElasticity = 1,
            AnnualTrendRate = 0,
            AnnualSeasonalityAmplitude = 0
        };

        var dataset = new SyntheticDemandSimulationGeneratorV2().Generate(
            snapshot, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 3), 9, options);

        Assert.All(dataset.Records, record =>
        {
            Assert.True(record.IsPromotion);
            Assert.Equal(95.99m, record.UnitPrice);
            Assert.Equal(record.UnitPrice * record.RealizedSalesQuantity, record.Revenue);
        });
    }

    [Fact]
    public void Generate_v2_marks_dataset_and_parameters_as_synthetic()
    {
        var snapshot = new CatalogImportService().Import(CatalogImportServiceTests.CreateImport());
        var dataset = new SyntheticDemandSimulationGeneratorV2().Generate(
            snapshot, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 2), 42);

        Assert.True(dataset.IsSynthetic);
        Assert.Equal("SyntheticDemandInventorySimulation", dataset.DatasetType);
        Assert.Equal(2, dataset.SchemaVersion);
        Assert.Equal("FNV-1a32 + SplitMix64-v1", dataset.RandomAlgorithm);
        Assert.Equal(snapshot.SnapshotId, dataset.SourceSnapshotId);
        Assert.Contains("no retailer sales", dataset.Provenance);
        Assert.Contains("SYNTHETIC SCENARIO ONLY", dataset.Warning);
        Assert.Equal(20, dataset.Parameters.InitialInventoryUnits);
        Assert.Equal(5, dataset.Parameters.DailyReplenishmentUnits);
    }

    [Fact]
    public void Generate_v2_rejects_invalid_weekday_multipliers()
    {
        var snapshot = new CatalogImportService().Import(CatalogImportServiceTests.CreateImport());
        var options = new SyntheticDemandSimulationOptions { WeekdayMultipliers = [1, 1, 1] };

        Assert.Throws<ArgumentException>(() => new SyntheticDemandSimulationGeneratorV2().Generate(
            snapshot, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 2), 1, options));
    }
}
