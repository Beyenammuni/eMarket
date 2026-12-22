namespace Pazora.ResearchCatalog.Models;

public sealed record ExternalCatalogImport
{
    public required CatalogSourceMetadata Source { get; init; }
    public required IReadOnlyList<ExternalCatalogProduct> Products { get; init; }
}

public sealed record CatalogSourceMetadata
{
    public required string Name { get; init; }
    public required string SourceUrl { get; init; }
    public string? TermsUrl { get; init; }
    public required DateTimeOffset CapturedAtUtc { get; init; }
    public required string CaptureMethod { get; init; }
}

public sealed record ExternalCatalogProduct
{
    public required string ExternalId { get; init; }
    public required string Name { get; init; }
    public required string CategoryPath { get; init; }
    public string? Brand { get; init; }
    public string? Barcode { get; init; }
    public string? UnitLabel { get; init; }
    public required decimal Price { get; init; }
    public required string CurrencyCode { get; init; }
    public required CatalogAvailability Availability { get; init; }
    public string? ProductUrl { get; init; }
    public string? ImageUrl { get; init; }
    public IReadOnlyList<ExternalCatalogVariant> Variants { get; init; } = [];
}

public sealed record ExternalCatalogVariant
{
    public required string ExternalId { get; init; }
    public required string Name { get; init; }
    public string? Barcode { get; init; }
    public string? UnitLabel { get; init; }
    public required decimal Price { get; init; }
    public required string CurrencyCode { get; init; }
    public required CatalogAvailability Availability { get; init; }
    public string? ProductUrl { get; init; }
}

public enum CatalogAvailability
{
    Unknown = 0,
    InStock = 1,
    OutOfStock = 2
}
