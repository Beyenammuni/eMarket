namespace eMarket.Domain.AI.Retail;

/// <summary>
/// Records a customer demand attempt and its fulfilled/unavailable quantities.
/// This is observed lost demand, not an estimate of latent demand.
/// </summary>
public sealed class MerchantUnfulfilledDemandEvent
{
    private MerchantUnfulfilledDemandEvent() { }

    private MerchantUnfulfilledDemandEvent(
        Guid id, Guid businessId, Guid branchId, Guid productId, Guid? variantId,
        DateTime occurredAtUtc, int requestedUnits, int fulfilledUnits,
        int unavailableUnits, string reason, string source, string sourceEventKey)
    {
        Id = id;
        BusinessId = businessId;
        BranchId = branchId;
        ProductId = productId;
        VariantId = variantId;
        OccurredAtUtc = occurredAtUtc;
        RequestedUnits = requestedUnits;
        FulfilledUnits = fulfilledUnits;
        UnavailableUnits = unavailableUnits;
        Reason = reason;
        Source = source;
        SourceEventKey = sourceEventKey;
    }

    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public Guid BranchId { get; private set; }
    public Guid ProductId { get; private set; }
    public Guid? VariantId { get; private set; }
    public DateTime OccurredAtUtc { get; private set; }
    public int RequestedUnits { get; private set; }
    public int FulfilledUnits { get; private set; }
    public int UnavailableUnits { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public string Source { get; private set; } = string.Empty;
    public string SourceEventKey { get; private set; } = string.Empty;

    public static MerchantUnfulfilledDemandEvent Create(
        Guid businessId, Guid branchId, Guid productId, Guid? variantId,
        DateTime occurredAtUtc, int requestedUnits, int fulfilledUnits,
        int unavailableUnits, string reason, string source, string sourceEventKey)
    {
        if (businessId == Guid.Empty || branchId == Guid.Empty || productId == Guid.Empty)
            throw new ArgumentException("Business, branch, and product are required.");
        if (occurredAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Demand event timestamp must be UTC.", nameof(occurredAtUtc));
        if (requestedUnits <= 0 || fulfilledUnits < 0 || unavailableUnits < 0 ||
            fulfilledUnits > requestedUnits || unavailableUnits != requestedUnits - fulfilledUnits)
            throw new ArgumentException("Requested, fulfilled, and unavailable units are inconsistent.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 100)
            throw new ArgumentException("A demand event reason is required.", nameof(reason));
        if (string.IsNullOrWhiteSpace(source) || source.Length > 30)
            throw new ArgumentException("A demand event source is required.", nameof(source));
        if (string.IsNullOrWhiteSpace(sourceEventKey) || sourceEventKey.Length > 180)
            throw new ArgumentException("A stable source event key is required.", nameof(sourceEventKey));

        return new MerchantUnfulfilledDemandEvent(Guid.NewGuid(), businessId, branchId,
            productId, variantId, occurredAtUtc, requestedUnits, fulfilledUnits,
            unavailableUnits, reason.Trim(), source.Trim(), sourceEventKey.Trim());
    }
}
