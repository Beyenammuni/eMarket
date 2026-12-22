namespace Pazora.ResearchCatalog.Models;

public sealed record SyntheticDailySalesDataset
{
    public required string DatasetId { get; init; }
    public required string DatasetType { get; init; }
    public required bool IsSynthetic { get; init; }
    public required string Provenance { get; init; }
    public required string Warning { get; init; }
    public required string SourceSnapshotId { get; init; }
    public required int RandomSeed { get; init; }
    public required DateOnly FromDate { get; init; }
    public required DateOnly ToDate { get; init; }
    public required DateTimeOffset GeneratedAtUtc { get; init; }
    public required IReadOnlyList<SyntheticDailySale> Records { get; init; }
}

public sealed record SyntheticDailySale
{
    public required DateOnly Date { get; init; }
    public required string ExternalProductId { get; init; }
    public string? ExternalVariantId { get; init; }
    public required string ProductName { get; init; }
    public string? VariantName { get; init; }
    public required int Quantity { get; init; }
    public required decimal UnitPrice { get; init; }
    public required decimal Revenue { get; init; }
    public required string CurrencyCode { get; init; }
}
