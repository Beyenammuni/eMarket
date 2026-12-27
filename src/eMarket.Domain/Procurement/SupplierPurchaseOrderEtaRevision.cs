using eMarket.Domain.Identity;

namespace eMarket.Domain.Procurement;

/// <summary>
/// Append-only history of supplier ETA commitments. Revision 1 is the first
/// supplier commitment and remains the basis for on-time reliability metrics.
/// </summary>
public sealed class SupplierPurchaseOrderEtaRevision
{
    private SupplierPurchaseOrderEtaRevision() { }

    private SupplierPurchaseOrderEtaRevision(
        Guid id, Guid purchaseOrderId, int revisionNumber,
        DateTime? previousCommittedArrivalAtUtc, DateTime committedArrivalAtUtc,
        UserId changedByUserId, string? reason, DateTime changedAtUtc)
    {
        Id = id;
        SupplierPurchaseOrderId = purchaseOrderId;
        RevisionNumber = revisionNumber;
        PreviousCommittedArrivalAtUtc = previousCommittedArrivalAtUtc;
        CommittedArrivalAtUtc = committedArrivalAtUtc;
        ChangedByUserId = changedByUserId;
        Reason = reason;
        ChangedAtUtc = changedAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid SupplierPurchaseOrderId { get; private set; }
    public int RevisionNumber { get; private set; }
    public DateTime? PreviousCommittedArrivalAtUtc { get; private set; }
    public DateTime CommittedArrivalAtUtc { get; private set; }
    public UserId ChangedByUserId { get; private set; } = default!;
    public string? Reason { get; private set; }
    public DateTime ChangedAtUtc { get; private set; }

    public static SupplierPurchaseOrderEtaRevision Record(
        Guid purchaseOrderId, int revisionNumber,
        DateTime? previousCommittedArrivalAtUtc, DateTime committedArrivalAtUtc,
        UserId changedByUserId, string? reason, DateTime changedAtUtc)
    {
        if (purchaseOrderId == Guid.Empty) throw new ArgumentException("A purchase order is required.", nameof(purchaseOrderId));
        if (revisionNumber <= 0) throw new ArgumentOutOfRangeException(nameof(revisionNumber));
        ArgumentNullException.ThrowIfNull(changedByUserId);
        if (previousCommittedArrivalAtUtc.HasValue && previousCommittedArrivalAtUtc.Value.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Previous ETA must be UTC.", nameof(previousCommittedArrivalAtUtc));
        if (committedArrivalAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Committed ETA must be UTC.", nameof(committedArrivalAtUtc));
        if (changedAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Change timestamp must be UTC.", nameof(changedAtUtc));
        if (committedArrivalAtUtc < changedAtUtc)
            throw new ArgumentException("Committed ETA must be in the future.", nameof(committedArrivalAtUtc));
        if (reason is { } reasonValue && reasonValue.Trim().Length > 500)
            throw new ArgumentException("ETA change reason cannot exceed 500 characters.", nameof(reason));

        return new SupplierPurchaseOrderEtaRevision(
            Guid.NewGuid(), purchaseOrderId, revisionNumber, previousCommittedArrivalAtUtc,
            committedArrivalAtUtc, changedByUserId,
            string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(), changedAtUtc);
    }
}
