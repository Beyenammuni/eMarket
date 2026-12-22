using Pazora.ResearchCatalog.Models;
using Pazora.ResearchCatalog.Services;

namespace eMarket.UnitTests.ResearchCatalog;

public sealed class CatalogImportServiceTests
{
    [Fact]
    public void Import_creates_snapshot_with_source_provenance_and_normalized_values()
    {
        var service = new CatalogImportService();
        var snapshot = service.Import(CreateImport());

        Assert.Equal(1, snapshot.ProductCount);
        Assert.Equal("Batman Sanal Market", snapshot.SourceName);
        Assert.Equal("TRY", snapshot.Products[0].CurrencyCode);
        Assert.Equal("Coffee / Turkish Coffee", snapshot.Products[0].CategoryPath);
        Assert.Equal(125.50m, snapshot.Products[0].Price);
        Assert.Single(snapshot.Products[0].Variants);
        Assert.Equal("sku-1-100g", snapshot.Products[0].Variants[0].ExternalId);
        Assert.Equal(64, snapshot.ContentSha256.Length);
        Assert.Contains("batman-sanal-market-", snapshot.SnapshotId);
    }

    [Fact]
    public void Import_rejects_duplicate_external_ids_case_insensitively()
    {
        var import = CreateImport();
        var duplicate = import.Products[0] with { ExternalId = "SKU-1" };
        var invalid = import with { Products = [import.Products[0], duplicate] };

        Assert.Throws<InvalidDataException>(() => new CatalogImportService().Import(invalid));
    }

    [Fact]
    public void Import_rejects_negative_prices()
    {
        var import = CreateImport();
        var invalidProduct = import.Products[0] with { Price = -0.01m };
        var invalid = import with { Products = [invalidProduct] };

        Assert.Throws<InvalidDataException>(() => new CatalogImportService().Import(invalid));
    }

    [Fact]
    public void Import_rejects_non_http_source_urls()
    {
        var import = CreateImport();
        var invalidSource = import.Source with { SourceUrl = "file:///private/catalog.json" };
        var invalid = import with { Source = invalidSource };

        Assert.Throws<InvalidDataException>(() => new CatalogImportService().Import(invalid));
    }

    internal static ExternalCatalogImport CreateImport()
        => new()
        {
            Source = new CatalogSourceMetadata
            {
                Name = "Batman Sanal Market",
                SourceUrl = "https://example.com/catalog",
                CapturedAtUtc = new DateTimeOffset(2026, 12, 23, 0, 0, 0, TimeSpan.Zero),
                CaptureMethod = "Authorized export"
            },
            Products =
            [
                new ExternalCatalogProduct
                {
                    ExternalId = "sku-1",
                    Name = "Turkish Coffee",
                    CategoryPath = "Coffee / Turkish Coffee",
                    Price = 125.50m,
                    CurrencyCode = "try",
                    Availability = CatalogAvailability.InStock,
                    Variants =
                    [
                        new ExternalCatalogVariant
                        {
                            ExternalId = "sku-1-100g",
                            Name = "100 g package",
                            UnitLabel = "100 g",
                            Price = 119.99m,
                            CurrencyCode = "TRY",
                            Availability = CatalogAvailability.InStock
                        }
                    ]
                }
            ]
        };
}
