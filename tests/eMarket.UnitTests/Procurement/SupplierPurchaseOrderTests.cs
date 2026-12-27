using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Procurement;

namespace eMarket.UnitTests.Procurement;

public sealed class SupplierPurchaseOrderTests
{
    private static readonly DateTime Now = new(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);

    private static SupplierPurchaseOrder Create(int units = 10, decimal commissionRate = 2m) =>
        SupplierPurchaseOrder.Submit(
            BusinessId.New(), BranchId.New(), BusinessId.New(), Guid.NewGuid(), Guid.NewGuid(),
            ProductId.New(), units, 25m, "TRY", commissionRate, Now);

    [Fact]
    public void Submit_SnapshotsVariantIdentityWithoutChangingLegacyProductOnlyOrders()
    {
        var productId = ProductId.New();
        var variantId = Guid.NewGuid();
        var supplier = BusinessId.New();
        var buyer = BusinessId.New();

        var variantOrder = SupplierPurchaseOrder.Submit(
            buyer, BranchId.New(), supplier, Guid.NewGuid(), Guid.NewGuid(),
            productId, 3, 42m, "TRY", 2m, Now, variantId);
        var legacyOrder = SupplierPurchaseOrder.Submit(
            BusinessId.New(), BranchId.New(), BusinessId.New(), Guid.NewGuid(), Guid.NewGuid(),
            ProductId.New(), 2, 20m, "TRY", 2m, Now);

        Assert.Equal(productId, variantOrder.ProductId);
        Assert.Equal(variantId, variantOrder.VariantId);
        Assert.Null(legacyOrder.VariantId);
    }

    [Fact]
    public void Submit_SnapshotsExpectedArrivalFromSupplierOfferLeadTime()
    {
        var now = Now;
        var order = SupplierPurchaseOrder.Submit(
            BusinessId.New(), BranchId.New(), BusinessId.New(), Guid.NewGuid(), Guid.NewGuid(),
            ProductId.New(), 4, 15m, "TRY", 2m, now, leadTimeDays: 6);

        Assert.Equal(now.AddDays(6), order.ExpectedArrivalAtUtc);
        Assert.Null(order.SupplierCommittedArrivalAtUtc);
        Assert.Equal(0, order.EtaRevision);
    }

    [Fact]
    public void SupplierEta_RequiresAcceptedOrderAndIncrementsRevision()
    {
        var order = Create();
        var firstEta = Now.AddDays(3);
        Assert.Throws<InvalidOperationException>(() =>
            order.UpdateSupplierCommittedArrival(firstEta, Now.AddMinutes(1)));

        order.Accept(Now.AddMinutes(1));
        Assert.Equal(1, order.UpdateSupplierCommittedArrival(firstEta, Now.AddMinutes(2)));
        Assert.Equal(firstEta, order.SupplierCommittedArrivalAtUtc);
        order.RecordReceipt(2, Now.AddMinutes(2).AddSeconds(30));

        var secondEta = Now.AddDays(4);
        Assert.Equal(2, order.UpdateSupplierCommittedArrival(secondEta, Now.AddMinutes(3)));
        Assert.Equal(secondEta, order.SupplierCommittedArrivalAtUtc);
        Assert.Equal(2, order.EtaRevision);
        Assert.Throws<InvalidOperationException>(() =>
            order.UpdateSupplierCommittedArrival(secondEta, Now.AddMinutes(4)));
        Assert.Throws<ArgumentException>(() =>
            order.UpdateSupplierCommittedArrival(Now.AddMinutes(2), Now.AddMinutes(4)));
    }

    [Fact]
    public void SupplierEta_CannotBeFirstDeclaredAfterPartialReceipt()
    {
        var order = Create();
        order.Accept(Now.AddMinutes(1));
        order.RecordReceipt(2, Now.AddMinutes(2));

        Assert.Throws<InvalidOperationException>(() =>
            order.UpdateSupplierCommittedArrival(Now.AddDays(2), Now.AddMinutes(3)));
    }

    [Fact]
    public void Submit_SnapshotsCommercialTermsAndStartsSubmitted()

    {
        var order = Create();

        Assert.Equal(10, order.OrderedUnits);
        Assert.Equal(250m, order.OrderedAmount);
        Assert.Equal(2m, order.CommissionRateSnapshot);
        Assert.Equal(0m, order.PlatformCommissionAmount);
        Assert.Equal(SupplierPurchaseOrderStatus.Submitted, order.Status);
    }

    [Fact]
    public void Accept_ThenPartialAndFullReceipt_CalculatesCommissionOnlyOnReceivedGoods()
    {
        var order = Create();
        order.Accept(Now.AddHours(1));

        order.RecordReceipt(4, Now.AddHours(2));
        Assert.Equal(SupplierPurchaseOrderStatus.PartiallyReceived, order.Status);
        Assert.Equal(100m, order.ReceivedAmount);
        Assert.Equal(2m, order.PlatformCommissionAmount);
        Assert.Equal(98m, order.SupplierPayableAmount);

        order.RecordReceipt(6, Now.AddHours(3));
        Assert.Equal(SupplierPurchaseOrderStatus.Received, order.Status);
        Assert.Equal(250m, order.ReceivedAmount);
        Assert.Equal(5m, order.PlatformCommissionAmount);
        Assert.Equal(245m, order.SupplierPayableAmount);
    }

    [Fact]
    public void Receipt_CannotExceedOutstandingQuantity()
    {
        var order = Create();
        order.Accept(Now.AddHours(1));

        Assert.Throws<ArgumentOutOfRangeException>(() => order.RecordReceipt(11, Now.AddHours(2)));
    }

    [Fact]
    public void Payment_CannotBeConfirmedBeforeFullReceipt_AndIsIdempotentlyRejected()
    {
        var order = Create();
        Assert.Throws<InvalidOperationException>(() => order.ConfirmPayment(Now.AddHours(1)));

        order.Accept(Now.AddHours(1));
        order.RecordReceipt(10, Now.AddHours(2));
        order.ConfirmPayment(Now.AddHours(3));

        Assert.Equal(Now.AddHours(3), order.PaymentConfirmedAtUtc);
        Assert.Throws<InvalidOperationException>(() => order.ConfirmPayment(Now.AddHours(4)));
    }

    [Fact]
    public void RejectAndCancel_OnlyApplyToValidStates()
    {
        var rejected = Create();
        rejected.Reject(Now.AddHours(1));
        Assert.Equal(SupplierPurchaseOrderStatus.Rejected, rejected.Status);
        Assert.Throws<InvalidOperationException>(() => rejected.Accept(Now.AddHours(2)));

        var cancelled = Create();
        cancelled.Cancel(Now.AddHours(1));
        Assert.Equal(SupplierPurchaseOrderStatus.Cancelled, cancelled.Status);
    }

    [Fact]
    public void Submit_RejectsSelfProcurementAndInvalidCommission()
    {
        var business = BusinessId.New();
        Assert.Throws<ArgumentException>(() => SupplierPurchaseOrder.Submit(
            business, BranchId.New(), business, Guid.NewGuid(), Guid.NewGuid(), ProductId.New(),
            1, 10m, "TRY", 2m, Now));

        Assert.Throws<ArgumentOutOfRangeException>(() => SupplierPurchaseOrder.Submit(
            BusinessId.New(), BranchId.New(), BusinessId.New(), Guid.NewGuid(), Guid.NewGuid(), ProductId.New(),
            1, 10m, "TRY", 101m, Now));
    }
}
