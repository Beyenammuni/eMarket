namespace Pazora.ResearchCatalog.Models;

public enum DairyProductFamily
{
    Milk = 1,
    Yogurt = 2,
    Ayran = 3
}

public sealed record DairyRetailSimulationOptions
{
    public required int RandomSeed { get; init; }
    public required DateOnly FromDate { get; init; }
    public required DateOnly ToDate { get; init; }

    public int SupplierArrivalDelayDays { get; init; }
    public double AnnualTrendRate { get; init; }
    public double AnnualSeasonalityAmplitude { get; init; } = 0.10;


    public double MarkdownStartRemainingShelfLifeRatio { get; init; } = 0.25;
    public decimal MaximumMarkdownRate { get; init; } = 0.30m;
}

public sealed record DairyProductProfile
{
    public required string ExternalProductId { get; init; }
    public required string ExternalVariantId { get; init; }
    public required string ProductName { get; init; }
    public required string CategoryPath { get; init; }
    public required DairyProductFamily Family { get; init; }
    public required decimal BaseUnitPrice { get; init; }
    public required string CurrencyCode { get; init; }

    // Research assumptions, not verified product-label facts.
    public required int AssumedShelfLifeDays { get; init; }
    public required double BaselineDailyDemand { get; init; }
    public required int InitialInventoryUnits { get; init; }
    public required int ReorderPointUnits { get; init; }
    public required int TargetOrderQuantity { get; init; }

    public required int SupplierLeadTimeDays { get; init; }
    public required int MinimumOrderQuantity { get; init; }
    public required int OrderMultiple { get; init; }
}

public sealed record DairyRetailSimulationDatasetV1
{
    public required string DatasetId { get; init; }
    public required string DatasetType { get; init; }
    public required int SchemaVersion { get; init; }
    public required bool IsSynthetic { get; init; }
    public required string Provenance { get; init; }
    public required string Warning { get; init; }
    public required string SourceSnapshotId { get; init; }
    public required DateOnly FromDate { get; init; }
    public required DateOnly ToDate { get; init; }
    public required DateTimeOffset GeneratedAtUtc { get; init; }
    public required string RandomAlgorithm { get; init; }

    public required DairyRetailSimulationOptions Parameters { get; init; }
    public required IReadOnlyList<DairyProductProfile> Products { get; init; }
    public required IReadOnlyList<DairyDailyRecordV1> DailyRecords { get; init; }
    public required IReadOnlyList<DairyPurchaseOrderRecordV1> PurchaseOrders { get; init; }
    public required IReadOnlyList<DairyLotRecordV1> Lots { get; init; }
    public required IReadOnlyList<DairyLotMovementRecordV1> LotMovements { get; init; }
}

public sealed record DairyDailyRecordV1
{
    public required DateOnly Date { get; init; }
    public required string ExternalProductId { get; init; }
    public required string ExternalVariantId { get; init; }

    public required int LatentDemandQuantity { get; init; }
    public required int OpeningInventoryQuantity { get; init; }
    public required int ReceivedQuantity { get; init; }
    public required int AvailableInventoryQuantity { get; init; }
    public required int RealizedSalesQuantity { get; init; }
    public required int LostSalesQuantity { get; init; }
    public required int ClosingInventoryQuantity { get; init; }

    public required int MarkdownSalesQuantity { get; init; }
    public required decimal MarkdownRate { get; init; }
    public required decimal Revenue { get; init; }
    public required int ExpiredWasteQuantity { get; init; }
}

public sealed record DairyPurchaseOrderRecordV1
{
    public required string PurchaseOrderId { get; init; }
    public required string ExternalProductId { get; init; }
    public required string ExternalVariantId { get; init; }
    public required DateOnly OrderDate { get; init; }
    public required DateOnly ExpectedArrivalDate { get; init; }
    public required DateOnly ActualArrivalDate { get; init; }
    public required int LeadTimeDays { get; init; }
    public required int OrderedQuantity { get; init; }
    public required int ReceivedQuantity { get; init; }
}

public sealed record DairyLotRecordV1
{
    public required string LotId { get; init; }
    public required string ExternalProductId { get; init; }
    public required string ExternalVariantId { get; init; }
    public required DateOnly ReceivedDate { get; init; }
    public required DateOnly ExpiryDate { get; init; }
    public required int ReceivedQuantity { get; init; }
}

public sealed record DairyLotMovementRecordV1
{
    public required DateOnly Date { get; init; }
    public required string LotId { get; init; }
    public required int OpeningLotQuantity { get; init; }
    public required int ReceivedQuantity { get; init; }
    public required int SoldQuantity { get; init; }
    public required int MarkdownSoldQuantity { get; init; }
    public required int ExpiredQuantity { get; init; }
    public required int ClosingLotQuantity { get; init; }
}



