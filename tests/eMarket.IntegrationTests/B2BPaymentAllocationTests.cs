using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Payments;
using eMarket.Domain.Procurement;
using eMarket.Infrastructure.Payments.Iyzico;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace eMarket.IntegrationTests;

public sealed class B2BPaymentAllocationTests
{
    private static SupplierPurchaseOrder Receipt(decimal price = 10.05m, int units = 1,
        decimal rate = 10m, string currency = "TRY")
    {
        var now = DateTime.UtcNow;
        var order = SupplierPurchaseOrder.Submit(BusinessId.New(), BranchId.New(), BusinessId.New(),
            Guid.NewGuid(), Guid.NewGuid(), ProductId.New(), units, price, currency, rate, now);
        order.Accept(now);
        order.RecordReceipt(units, now);
        return order;
    }

    private static readonly PaymentBuyer Buyer = new(Guid.NewGuid(), "Test", "Buyer", "test@example.org",
        "+905000000001", "test");
    private static readonly PaymentGatewayAddress Address = new("Buyer", Buyer.Phone, "Street", "City",
        "District", "00000", "", "", "", "", null, null);

    private static PaymentGatewayRequest Request(SupplierPurchaseOrder order, Payment payment) =>
        PurchaseOrderCheckout.CreateRequest(payment, order, order.Id, order.SupplierBusinessId, "supplier",
            "Product", "https://example.invalid", Buyer, Address).Value!;

    [Theory]
    [InlineData(1005, 1, 10, 101, "9.04")]
    [InlineData(335, 3, 10, 101, "9.04")]
    [InlineData(9999, 1, 10, 1000, "89.99")]
    [InlineData(5, 1, 10, 1, "0.04")]
    [InlineData(1000, 1, 0, 0, "10.00")]
    public void ReceiptAmountsReachIyzicoWithoutRoundingSellerAgain(
        int cents, int units, int rate, int commissionCents, string seller)
    {
        var order = Receipt(cents / 100m, units, rate);
        var payment = Payment.CreateForPurchaseOrder(order, PaymentMethod.Card).Value!;
        Assert.Equal(order.Id, payment.PurchaseOrderId);
        Assert.Equal(order.Currency, payment.Amount.Currency.ToString());
        Assert.Equal(order.CommissionRateSnapshot, payment.PlatformCommissionRate);
        Assert.Equal(order.ReceivedAmount, payment.Amount.Amount);
        Assert.Equal(commissionCents / 100m, payment.PlatformCommissionAmount.Amount);
        Assert.Equal(order.PlatformCommissionAmount, payment.PlatformCommissionAmount.Amount);
        Assert.Equal(order.SupplierPayableAmount, payment.SellerAmount.Amount);
        Assert.Equal(payment.Amount.Amount, payment.PlatformCommissionAmount.Amount + payment.SellerAmount.Amount);
        var request = Request(order, payment);
        Assert.True(request.PurchaseOrderCheckout!.Matches(request));
        Assert.Equal(order.SupplierPayableAmount, Assert.Single(request.Items).OriginalSellerAmount);
        var basket = Assert.Single(IyzicoPaymentGateway.CreateBasketItems(request));
        Assert.Equal("supplier", basket.SubMerchantKey);
        Assert.Equal(seller, basket.SubMerchantPrice);
        Assert.Equal(order.ReceivedAmount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture), basket.Price);
    }

    [Fact]
    public void RequestMustMatchPurchaseOrderAndSupplier()
    {
        var order = Receipt();
        var payment = Payment.CreateForPurchaseOrder(order, PaymentMethod.Card).Value!;
        Assert.False(payment.MatchesPurchaseOrder(Receipt()));
        Assert.True(PurchaseOrderCheckout.CreateRequest(payment, order, Guid.NewGuid(), order.SupplierBusinessId,
            "supplier", "Product", "callback", Buyer, Address).IsFailure);
        Assert.True(PurchaseOrderCheckout.CreateRequest(payment, order, order.Id, BusinessId.New(),
            "supplier", "Product", "callback", Buyer, Address).IsFailure);
        Assert.True(PurchaseOrderCheckout.CreateRequest(payment, order, order.Id, order.SupplierBusinessId,
            " ", "Product", "callback", Buyer, Address).IsFailure);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("ZZZ")]
    public void RejectsInvalidCurrency(string currency) =>
        Assert.True(Payment.CreateForPurchaseOrder(Receipt(currency: currency), PaymentMethod.Card).IsFailure);

    [Theory]
    [InlineData(nameof(SupplierPurchaseOrder.SupplierPayableAmount), 905)]
    [InlineData(nameof(SupplierPurchaseOrder.PlatformCommissionAmount), 100)]
    [InlineData(nameof(SupplierPurchaseOrder.ReceivedAmount), 1006)]
    [InlineData(nameof(SupplierPurchaseOrder.CommissionRateSnapshot), 1500)]
    [InlineData(nameof(SupplierPurchaseOrder.UnitPriceSnapshot), 1004)]
    public void RejectsInconsistentStoredReceiptBeforeCreatingPaymentOrRequest(string field, int cents)
    {
        var order = Receipt();
        var payment = Payment.CreateForPurchaseOrder(order, PaymentMethod.Card).Value!;
        // Simulate inconsistent values read from storage, bypassing the receipt calculation.
        typeof(SupplierPurchaseOrder).GetProperty(field)!.SetValue(order, cents / 100m);

        Assert.True(Payment.CreateForPurchaseOrder(order, PaymentMethod.Card).IsFailure);
        Assert.False(payment.MatchesPurchaseOrder(order));
        Assert.True(PurchaseOrderCheckout.CreateRequest(payment, order, order.Id, order.SupplierBusinessId,
            "supplier", "Product", "callback", Buyer, Address).IsFailure);
    }

    [Fact]
    public async Task InconsistentBasketFailsBeforeProviderInitialization()
    {
        var order = Receipt();
        var request = Request(order, Payment.CreateForPurchaseOrder(order, PaymentMethod.Card).Value!);
        var item = Assert.Single(request.Items);
        var gateway = new IyzicoPaymentGateway(Options.Create(new IyzicoOptions()),
            NullLogger<IyzicoPaymentGateway>.Instance);
        foreach (var invalid in new[]
        {
            request with { PurchaseOrderCheckout = null },
            request with { PurchaseOrderId = Guid.NewGuid() },
            request with { PaymentId = Guid.NewGuid() },
            request with { OrderId = Guid.NewGuid() },
            request with { CheckoutId = Guid.NewGuid() },
            request with { Currency = "USD" },
            request with { Amount = 10.06m },
            request with { Merchant = new PaymentGatewayMerchant("other", 10m) },
            request with { Items = Array.Empty<PaymentGatewayItem>() },
            request with { Items = new[] { item, item } },
            request with { Items = new[] { item with { OriginalSellerAmount = null } } },
            request with { Items = new[] { item with { OriginalSellerAmount = 9.05m } } },
            request with { Items = new[] { item with { Quantity = 2 } } },
            request with { Items = new[] { item with { Merchant = new PaymentGatewayMerchant("other", 10m) } } }
        })
        {
            var result = await gateway.CreatePaymentAsync(invalid);
            Assert.Equal(PaymentCreationStatus.LocalValidationFailed, result.CreationStatus);
        }
    }

    [Fact]
    public void SubscriptionRetainsRateCalculationAndOrderRetainsSnapshotAmount()
    {
        var item = new PaymentGatewayItem(Guid.NewGuid(), "Product", 10.05m, 1, OriginalSellerAmount: 9.04m);
        var subscription = new PaymentGatewayRequest(Guid.NewGuid(), null, Guid.NewGuid(),
            PaymentGatewayPaymentType.Subscription, 10.05m, "TRY", "callback", Buyer,
            new PaymentGatewayMerchant("seller", 10m), Address, new[] { item });
        Assert.Equal("9.05", Assert.Single(IyzicoPaymentGateway.CreateBasketItems(subscription)).SubMerchantPrice);
        var order = subscription with { PaymentType = PaymentGatewayPaymentType.Order, SubscriptionId = null,
            OrderId = Guid.NewGuid() };
        Assert.Equal("9.04", Assert.Single(IyzicoPaymentGateway.CreateBasketItems(order)).SubMerchantPrice);
    }
}
