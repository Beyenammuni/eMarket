using Pazora.ResearchCatalog.Services;

namespace eMarket.UnitTests.ResearchCatalog;

public sealed class SyntheticSalesGeneratorTests
{
    [Fact]
    public void Generate_is_reproducible_for_same_snapshot_range_and_seed()
    {
        var snapshot = new CatalogImportService().Import(CatalogImportServiceTests.CreateImport());
        var generator = new SyntheticSalesGenerator();
        var from = new DateOnly(2026, 1, 1);
        var to = new DateOnly(2026, 1, 7);

        var first = generator.Generate(snapshot, from, to, 4201);
        var second = generator.Generate(snapshot, from, to, 4201);

        Assert.Equal(first.Records.ToArray(), second.Records.ToArray());
        Assert.Equal(7, first.Records.Count);
        Assert.All(first.Records, record => Assert.Equal("sku-1-100g", record.ExternalVariantId));
    }

    [Fact]
    public void Generate_marks_every_dataset_as_synthetic_and_keeps_snapshot_reference()
    {
        var snapshot = new CatalogImportService().Import(CatalogImportServiceTests.CreateImport());
        var dataset = new SyntheticSalesGenerator().Generate(
            snapshot,
            new DateOnly(2026, 1, 1),
            new DateOnly(2026, 1, 3),
            42);

        Assert.True(dataset.IsSynthetic);
        Assert.Equal("SyntheticDailySales", dataset.DatasetType);
        Assert.Equal(snapshot.SnapshotId, dataset.SourceSnapshotId);
        Assert.All(dataset.Records, record => Assert.Equal(119.99m, record.UnitPrice));
        Assert.Contains("not supplied by the source retailer", dataset.Provenance);
        Assert.Contains("TEST DATA ONLY", dataset.Warning);
        Assert.All(dataset.Records, record =>
        {
            Assert.InRange(record.Quantity, 0, 8);
            Assert.Equal(record.UnitPrice * record.Quantity, record.Revenue);
        });
    }

    [Fact]
    public void Generate_rejects_date_ranges_longer_than_one_year()
    {
        var snapshot = new CatalogImportService().Import(CatalogImportServiceTests.CreateImport());

        Assert.Throws<ArgumentException>(() => new SyntheticSalesGenerator().Generate(
            snapshot,
            new DateOnly(2026, 1, 1),
            new DateOnly(2027, 1, 2),
            1));
    }
}
