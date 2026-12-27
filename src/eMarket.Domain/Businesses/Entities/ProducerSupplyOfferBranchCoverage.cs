using eMarket.Domain.Businesses;

namespace eMarket.Domain.Businesses.Entities;

/// <summary>
/// Explicit supplier confirmation that an offer can be delivered to one buyer branch.
/// IsLocal is intentionally not used as a substitute for this record.
/// </summary>
public sealed class ProducerSupplyOfferBranchCoverage
{
    private ProducerSupplyOfferBranchCoverage() { }

    private ProducerSupplyOfferBranchCoverage(
        Guid id, Guid supplyOfferId, BranchId branchId, DateTime createdAtUtc)
    {
        Id = id;
        SupplyOfferId = supplyOfferId;
        BranchId = branchId;
        IsActive = true;
        CreatedAtUtc = createdAtUtc;
        UpdatedAtUtc = createdAtUtc;
    }

    public Guid Id { get; private set; }
    public Guid SupplyOfferId { get; private set; }
    public BranchId BranchId { get; private set; } = default!;
    public bool IsActive { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }

    public static ProducerSupplyOfferBranchCoverage Create(
        Guid supplyOfferId, BranchId branchId, DateTime nowUtc)
    {
        if (supplyOfferId == Guid.Empty) throw new ArgumentException("A supplier offer is required.", nameof(supplyOfferId));
        ArgumentNullException.ThrowIfNull(branchId);
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("Timestamp must be UTC.", nameof(nowUtc));
        return new ProducerSupplyOfferBranchCoverage(Guid.NewGuid(), supplyOfferId, branchId, nowUtc);
    }

    public void SetServiceable(bool isServiceable, DateTime nowUtc)
    {
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("Timestamp must be UTC.", nameof(nowUtc));
        IsActive = isServiceable;
        UpdatedAtUtc = nowUtc;
    }
}
