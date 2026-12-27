using eMarket.Domain.Procurement;

namespace eMarket.UnitTests.Procurement;

public sealed class SupplierPurchaseOrderReceiptTests
{
    private static readonly DateTime ReceivedAtUtc =
        new(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Record_PersistsImmutableReceiptEvidenceAndNormalizesWhitespace()
    {
        var orderId = Guid.NewGuid();
        var lotId = Guid.NewGuid();
        var receipt = SupplierPurchaseOrderReceipt.Record(
            orderId, lotId, "  mobile-retry-001  ", 4, " LOT-004 ",
            DateOnly.FromDateTime(ReceivedAtUtc).AddDays(10), " Refrigerated ",
            ReceivedAtUtc);

        Assert.Equal(orderId, receipt.SupplierPurchaseOrderId);
        Assert.Equal(lotId, receipt.InventoryLotId);
        Assert.Equal("mobile-retry-001", receipt.IdempotencyKey);
        Assert.Equal("LOT-004", receipt.LotCode);
        Assert.Equal("Refrigerated", receipt.StorageCondition);
        Assert.Equal(4, receipt.Quantity);
    }

    [Fact]
    public void MatchesRequest_OnlyAcceptsAnIdenticalReceiptPayload()
    {
        var receipt = SupplierPurchaseOrderReceipt.Record(
            Guid.NewGuid(), Guid.NewGuid(), "retry-002", 3, "LOT-003",
            DateOnly.FromDateTime(ReceivedAtUtc).AddDays(5), "Frozen", ReceivedAtUtc);

        Assert.True(receipt.MatchesRequest(
            3, "LOT-003", DateOnly.FromDateTime(ReceivedAtUtc).AddDays(5), "Frozen"));
        Assert.False(receipt.MatchesRequest(
            4, "LOT-003", DateOnly.FromDateTime(ReceivedAtUtc).AddDays(5), "Frozen"));
        Assert.False(receipt.MatchesRequest(
            3, "LOT-OTHER", DateOnly.FromDateTime(ReceivedAtUtc).AddDays(5), "Frozen"));
        Assert.False(receipt.MatchesRequest(
            3, "LOT-003", DateOnly.FromDateTime(ReceivedAtUtc).AddDays(6), "Frozen"));
        Assert.False(receipt.MatchesRequest(
            3, "LOT-003", DateOnly.FromDateTime(ReceivedAtUtc).AddDays(5), "Ambient"));
    }

    [Fact]
    public void Record_RejectsInvalidReceiptIdentityAndQuantities()
    {
        Assert.Throws<ArgumentException>(() => SupplierPurchaseOrderReceipt.Record(
            Guid.Empty, Guid.NewGuid(), "key", 1, "LOT", null, null, ReceivedAtUtc));
        Assert.Throws<ArgumentException>(() => SupplierPurchaseOrderReceipt.Record(
            Guid.NewGuid(), Guid.Empty, "key", 1, "LOT", null, null, ReceivedAtUtc));
        Assert.Throws<ArgumentException>(() => SupplierPurchaseOrderReceipt.Record(
            Guid.NewGuid(), Guid.NewGuid(), " ", 1, "LOT", null, null, ReceivedAtUtc));
        Assert.Throws<ArgumentOutOfRangeException>(() => SupplierPurchaseOrderReceipt.Record(
            Guid.NewGuid(), Guid.NewGuid(), "key", 0, "LOT", null, null, ReceivedAtUtc));
    }
}
