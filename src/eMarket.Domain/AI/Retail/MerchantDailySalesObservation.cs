namespace eMarket.Domain.AI.Retail;

/// <summary>
/// A product/variant sales observation for a merchant business date.
/// Zero units are valid only when explicitly supplied as a complete observation.
/// </summary>
public sealed class MerchantDailySalesObservation
{
    private MerchantDailySalesObservation() { }

    private MerchantDailySalesObservation(
        Guid id, Guid businessId, Guid branchId, Guid productId, Guid? variantId,
        DateOnly businessDate, int unitsSold, int returnedUnits, int cancelledUnits,
        decimal grossRevenue, decimal netRevenue, decimal discountAmount,
        string currency, bool isComplete, bool isExplicitZeroSales,
        string source, string sourceRecordKey, DateTime observedAtUtc,
        Guid? closeoutId)
    {
        Id = id;
        BusinessId = businessId;
        BranchId = branchId;
        ProductId = productId;
        VariantId = variantId;
        BusinessDate = businessDate;
        UnitsSold = unitsSold;
        ReturnedUnits = returnedUnits;
        CancelledUnits = cancelledUnits;
        GrossRevenue = grossRevenue;
        NetRevenue = netRevenue;
        DiscountAmount = discountAmount;
        Currency = currency;
        IsComplete = isComplete;
        IsExplicitZeroSales = isExplicitZeroSales;
        Source = source;
        SourceRecordKey = sourceRecordKey;
        ObservedAtUtc = observedAtUtc;
        CloseoutId = closeoutId;
    }

    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid? VariantId { get; private set; }
    public DateOnly BusinessDate { get; private set; }
    public int UnitsSold { get; private set; }
    public int ReturnedUnits { get; private set; }
    public int CancelledUnits { get; private set; }
    public decimal GrossRevenue { get; private set; }
    public decimal NetRevenue { get; private set; }
    public decimal DiscountAmount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public bool IsComplete { get; private set; }
    public bool IsExplicitZeroSales { get; private set; }
    public string Source { get; private set; } = string.Empty;
    public string SourceRecordKey { get; private set; } = string.Empty;
    public DateTime ObservedAtUtc { get; private set; }
    public Guid? CloseoutId { get; private set; }

    /// <summary>Net retained units; kept separate from gross observed sales.</summary>
    public int NetUnitsSold => UnitsSold - ReturnedUnits;

    public static MerchantDailySalesObservation Create(
        Guid businessId, Guid branchId, Guid productId, Guid? variantId,
        DateOnly businessDate, int unitsSold, int returnedUnits, int cancelledUnits,
        decimal grossRevenue, decimal netRevenue, decimal discountAmount,
        string currency, bool isComplete, bool isExplicitZeroSales,
        string source, string sourceRecordKey, DateTime observedAtUtc,
        Guid? closeoutId = null)
    {
        if (businessId == Guid.Empty || branchId == Guid.Empty || productId == Guid.Empty)
            throw new ArgumentException("Business, branch, and product are required.");
        if (unitsSold < 0 || returnedUnits < 0 || cancelledUnits < 0)
            throw new ArgumentOutOfRangeException(nameof(unitsSold), "Unit counts cannot be negative.");
        if (returnedUnits > unitsSold)
            throw new ArgumentException("Returned units cannot exceed gross units sold.", nameof(returnedUnits));
        if (grossRevenue < 0m || netRevenue < 0m || discountAmount < 0m)
            throw new ArgumentOutOfRangeException(nameof(grossRevenue), "Revenue and discount amounts cannot be negative.");
        if (netRevenue > grossRevenue)
            throw new ArgumentException("Net revenue cannot exceed gross revenue.", nameof(netRevenue));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new ArgumentException("A three-letter currency is required.", nameof(currency));
        if (string.IsNullOrWhiteSpace(source) || source.Length > 30)
            throw new ArgumentException("A source is required.", nameof(source));
        if (string.IsNullOrWhiteSpace(sourceRecordKey) || sourceRecordKey.Length > 180)
            throw new ArgumentException("A stable source record key is required.", nameof(sourceRecordKey));
        if (observedAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Observation timestamp must be UTC.", nameof(observedAtUtc));
        if (isComplete && closeoutId is null)
            throw new ArgumentException("A complete daily observation must reference a reconciled closeout.", nameof(closeoutId));
        if (isExplicitZeroSales && (!isComplete || unitsSold != 0 || returnedUnits != 0 ||
            cancelledUnits != 0 || grossRevenue != 0m || netRevenue != 0m || discountAmount != 0m))
            throw new ArgumentException("Explicit zero sales must be a complete all-zero observation.", nameof(isExplicitZeroSales));
        if (isExplicitZeroSales && closeoutId is null)
            throw new ArgumentException("An explicit zero-sales observation must reference a completed closeout.", nameof(closeoutId));

        return new MerchantDailySalesObservation(Guid.NewGuid(), businessId, branchId,
            productId, variantId, businessDate, unitsSold, returnedUnits, cancelledUnits,
            grossRevenue, netRevenue, discountAmount, currency.Trim().ToUpperInvariant(),
            isComplete, isExplicitZeroSales, source.Trim(), sourceRecordKey.Trim(),
            observedAtUtc, closeoutId);
    }
}
