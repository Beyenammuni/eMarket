using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Payments;

namespace eMarket.UnitTests.Payments;

public sealed class PaymentPurchaseOrderReferenceTests
{
    [Fact]
    public void CreateForPurchaseOrder_StoresPurchaseOrderReferenceAndCommission()
    {
        var purchaseOrderId = Guid.NewGuid();

        var result = Payment.CreateForPurchaseOrder(
            purchaseOrderId,
            Money.Create(1000m, Currency.TRY),
            PaymentMethod.Card,
            2.5m);

        Assert.False(result.IsFailure);
        Assert.Equal(purchaseOrderId, result.Value.PurchaseOrderId);
        Assert.Null(result.Value.OrderId);
        Assert.Null(result.Value.SubscriptionId);
        Assert.Equal(25m, result.Value.PlatformCommissionAmount.Amount);
        Assert.Equal(975m, result.Value.SellerAmount.Amount);
    }

    [Fact]
    public void Create_RejectsMissingOrMultiplePaymentReferences()
    {
        var amount = Money.Create(100m, Currency.TRY);

        var missing = Payment.Create(
            null, null, amount, PaymentMethod.Card, 2m);
        var multiple = Payment.Create(
            Guid.NewGuid(), Guid.NewGuid(), amount, PaymentMethod.Card, 2m);

        Assert.True(missing.IsFailure);
        Assert.True(multiple.IsFailure);
    }

    [Fact]
    public void CreateForPurchaseOrder_RejectsEmptyReference()
    {
        var result = Payment.CreateForPurchaseOrder(
            Guid.Empty,
            Money.Create(100m, Currency.TRY),
            PaymentMethod.Card,
            2m);

        Assert.True(result.IsFailure);
    }
}
