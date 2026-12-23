namespace Pazora.ResearchCatalog.Models;

public sealed record SyntheticDemandSimulationOptions
{
    public double BaselineDailyDemand { get; init; } = 2.0;
    public int InitialInventoryUnits { get; init; } = 20;
    public int DailyReplenishmentUnits { get; init; } = 5;
    public int MaximumInventoryUnits { get; init; } = 30;
    public double AnnualTrendRate { get; init; } = 0.05;
    public double AnnualSeasonalityAmplitude { get; init; } = 0.15;
    public IReadOnlyList<double> WeekdayMultipliers { get; init; } = [0.90, 0.95, 1.00, 1.00, 1.05, 1.15, 1.10];
    public double PromotionProbabilityPerDay { get; init; }
    public double PromotionDiscountRate { get; init; } = 0.10;
    public double PromotionPriceElasticity { get; init; } = 1.0;
    public IReadOnlyDictionary<string, double> ProductDemandMultipliers { get; init; }
        = new Dictionary<string, double>(StringComparer.Ordinal);
    public IReadOnlyDictionary<string, double> CategoryDemandMultipliers { get; init; }
        = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
}

public sealed record SyntheticDemandSimulationDatasetV2
{
    public required string DatasetId { get; init; }
    public required string DatasetType { get; init; }
    public required int SchemaVersion { get; init; }
    public required bool IsSynthetic { get; init; }
    public required string Provenance { get; init; }
    public required string Warning { get; init; }
    public required string SourceSnapshotId { get; init; }
    public required int RandomSeed { get; init; }
    public required string RandomAlgorithm { get; init; }
    public required DateOnly FromDate { get; init; }
    public required DateOnly ToDate { get; init; }
    public required DateTimeOffset GeneratedAtUtc { get; init; }
    public required SyntheticDemandSimulationOptions Parameters { get; init; }
    public required IReadOnlyList<SyntheticDemandSimulationRecordV2> Records { get; init; }
}

public sealed record SyntheticDemandSimulationRecordV2
{
    public required DateOnly Date { get; init; }
    public required string ExternalProductId { get; init; }
    public string? ExternalVariantId { get; init; }
    public required string ProductName { get; init; }
    public string? VariantName { get; init; }
    public required string CategoryPath { get; init; }
    public required int LatentDemandQuantity { get; init; }
    public required int OpeningInventoryQuantity { get; init; }
    public required int ReplenishmentQuantity { get; init; }
    public required int AvailableInventoryQuantity { get; init; }
    public required int RealizedSalesQuantity { get; init; }
    public required int LostSalesQuantity { get; init; }
    public required int ClosingInventoryQuantity { get; init; }
    public required decimal BaseUnitPrice { get; init; }
    public required decimal UnitPrice { get; init; }
    public required bool IsPromotion { get; init; }
    public required decimal Revenue { get; init; }
    public required string CurrencyCode { get; init; }
}
