namespace eMarket.Domain.AI.Retail;

/// <summary>An immutable timestamped inventory availability observation.</summary>
public sealed class MerchantInventoryAvailabilityObservation
{
    private MerchantInventoryAvailabilityObservation() { }

    private MerchantInventoryAvailabilityObservation(
        Guid id, Guid businessId, Guid branchId, Guid productId, Guid? variantId,
        DateTime capturedAtUtc, int onHandUnits, int reservedUnits, int unavailableUnits, int sellableUnits,
        string source, string sourceRecordKey)
    {
        Id = id;
        BusinessId = businessId;
        BranchId = branchId;
        ProductId = productId;
        VariantId = variantId;
        CapturedAtUtc = capturedAtUtc;
        OnHandUnits = onHandUnits;
        ReservedUnits = reservedUnits;
        UnavailableUnits = unavailableUnits;
        SellableUnits = sellableUnits;
        Source = source;
        SourceRecordKey = sourceRecordKey;
    }

    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid? VariantId { get; private set; }
    public DateTime CapturedAtUtc { get; private set; }
    public int OnHandUnits { get; private set; }
    public int ReservedUnits { get; private set; }
    public int UnavailableUnits { get; private set; }
    public int SellableUnits { get; private set; }
    public string Source { get; private set; } = string.Empty;
    public string SourceRecordKey { get; private set; } = string.Empty;

    public bool IsStockout => SellableUnits == 0;

    public static MerchantInventoryAvailabilityObservation Create(
        Guid businessId, Guid branchId, Guid productId, Guid? variantId,
        DateTime capturedAtUtc, int onHandUnits, int reservedUnits,
        int unavailableUnits, int sellableUnits, string source, string sourceRecordKey)
    {
        if (businessId == Guid.Empty || branchId == Guid.Empty || productId == Guid.Empty)
            throw new ArgumentException("Business, branch, and product are required.");
        if (capturedAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Availability timestamp must be UTC.", nameof(capturedAtUtc));
        if (onHandUnits < 0 || reservedUnits < 0 || unavailableUnits < 0 || sellableUnits < 0 ||
            reservedUnits + unavailableUnits > onHandUnits ||
            sellableUnits != onHandUnits - reservedUnits - unavailableUnits)
            throw new ArgumentException("Availability quantities are inconsistent.");
        if (string.IsNullOrWhiteSpace(source) || source.Length > 30)
            throw new ArgumentException("An availability source is required.", nameof(source));
        if (string.IsNullOrWhiteSpace(sourceRecordKey) || sourceRecordKey.Length > 180)
            throw new ArgumentException("A stable source record key is required.", nameof(sourceRecordKey));

        return new MerchantInventoryAvailabilityObservation(Guid.NewGuid(), businessId,
            branchId, productId, variantId, capturedAtUtc, onHandUnits, reservedUnits,
            unavailableUnits, sellableUnits, source.Trim(), sourceRecordKey.Trim());
    }
}
