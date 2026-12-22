namespace Pazora.ResearchCatalog.Models;

public sealed record PublicCatalogSnapshot
{
    public required string SnapshotId { get; init; }
    public required string ContentSha256 { get; init; }
    public required string SourceName { get; init; }
    public required string SourceUrl { get; init; }
    public string? TermsUrl { get; init; }
    public required string CaptureMethod { get; init; }
    public required DateTimeOffset CapturedAtUtc { get; init; }
    public required DateTimeOffset ImportedAtUtc { get; init; }
    public required int ProductCount { get; init; }
    public required IReadOnlyList<PublicCatalogProductSnapshot> Products { get; init; }
}

public sealed record PublicCatalogProductSnapshot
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
    public IReadOnlyList<PublicCatalogVariantSnapshot> Variants { get; init; } = [];
}

public sealed record PublicCatalogVariantSnapshot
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
