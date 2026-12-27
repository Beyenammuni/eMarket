using eMarket.Domain.Identity;
using eMarket.Domain.Procurement;

namespace eMarket.UnitTests.Procurement;

public sealed class SupplierPurchaseOrderEtaRevisionTests
{
    private static readonly DateTime ChangedAtUtc =
        new(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Record_PreservesInitialAndChangedSupplierCommitments()
    {
        var previousEta = ChangedAtUtc.AddDays(2);
        var committedEta = ChangedAtUtc.AddDays(4);
        var userId = UserId.New();

        var revision = SupplierPurchaseOrderEtaRevision.Record(
            Guid.NewGuid(), 2, previousEta, committedEta, userId,
            "Supplier reported transport delay", ChangedAtUtc);

        Assert.Equal(2, revision.RevisionNumber);
        Assert.Equal(previousEta, revision.PreviousCommittedArrivalAtUtc);
        Assert.Equal(committedEta, revision.CommittedArrivalAtUtc);
        Assert.Equal(userId, revision.ChangedByUserId);
        Assert.Equal("Supplier reported transport delay", revision.Reason);
    }

    [Fact]
    public void Record_RejectsPastEtaAndInvalidRevision()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SupplierPurchaseOrderEtaRevision.Record(
                Guid.NewGuid(), 0, null, ChangedAtUtc.AddDays(1),
                UserId.New(), null, ChangedAtUtc));

        Assert.Throws<ArgumentException>(() =>
            SupplierPurchaseOrderEtaRevision.Record(
                Guid.NewGuid(), 1, null, ChangedAtUtc.AddSeconds(-1),
                UserId.New(), null, ChangedAtUtc));
    }
}
