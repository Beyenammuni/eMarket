using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Application.Sales.Payments.Commands.CreatePayment;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Payments;

namespace eMarket.UnitTests.Payments;

public sealed class OrderBasketAllocationTests
{
    private static (Payment Payment, SnapshotBasketLine Line) Fixture()
    {
        var line = new SnapshotBasketLine(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), "Product", 100m, 1, Currency.TRY, "merchant-a");
        var payment = Payment.Create(line.OrderId, Money.Create(100m, Currency.TRY), PaymentMethod.Card, 10m).Value!;
        Assert.True(payment.SetCommissionSnapshot(new[] { CommissionSnapshotLine.Create(line.OrderId, line.BusinessId, line.OrderItemId, line.ProviderBasketItemId, 100m, 10m, Currency.TRY) }).IsSuccess);
        return (payment, line);
    }

    [Fact]
    public void SingleMerchant_UsesOriginalSellerAndProviderId()
    {
        var (payment, line) = Fixture();
        var result = SnapshotBasketAllocation.Create(payment, new[] { line });
        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Value!);
        Assert.Equal(90m, item.OriginalSellerAmount);
        Assert.Equal(10m, item.Merchant!.PlatformCommissionRate);
        Assert.Equal(line.ProviderBasketItemId, item.ProductId);
        Assert.Equal(line.SubMerchantKey, item.Merchant.SubMerchantKey);
    }

    [Theory]
    [InlineData("order")]
    [InlineData("item")]
    [InlineData("business")]
    [InlineData("provider")]
    [InlineData("currency")]
    [InlineData("price")]
    [InlineData("quantity")]
    [InlineData("key")]
    public void Mismatch_IsRejected(string field)
    {
        var (payment, line) = Fixture();
        var invalid = field switch
        {
            "order" => line with { OrderId = Guid.NewGuid() },
            "item" => line with { OrderItemId = Guid.NewGuid() },
            "business" => line with { BusinessId = Guid.NewGuid() },
            "provider" => line with { ProviderBasketItemId = Guid.NewGuid() },
            "currency" => line with { Currency = Currency.USD },
            "price" => line with { UnitPrice = 99m },
            "quantity" => line with { Quantity = 0 },
            _ => line with { SubMerchantKey = "" }
        };
        Assert.True(SnapshotBasketAllocation.Create(payment, new[] { invalid }).IsFailure);
    }

    [Fact]
    public void MissingDuplicateExtraAndNullLines_AreRejected()
    {
        var (payment, line) = Fixture();
        Assert.True(SnapshotBasketAllocation.Create(payment, Array.Empty<SnapshotBasketLine>()).IsFailure);
        Assert.True(SnapshotBasketAllocation.Create(payment, new[] { line, line }).IsFailure);
        Assert.True(SnapshotBasketAllocation.Create(payment, new[] { line, line with { OrderItemId = Guid.NewGuid() } }).IsFailure);
        Assert.True(SnapshotBasketAllocation.Create(payment, new SnapshotBasketLine[] { null! }).IsFailure);
        Assert.True(SnapshotBasketAllocation.Create(payment, null!).IsFailure);
        Assert.True(SnapshotBasketAllocation.Create(null!, new[] { line }).IsFailure);
    }

    [Fact]
    public void MultipleMerchantsAndDelivery_PreserveIndependentAllocations()
    {
        var (_, a) = Fixture();
        var b = a with { OrderId = Guid.NewGuid(), BusinessId = Guid.NewGuid(), OrderItemId = Guid.NewGuid(), SubMerchantKey = "merchant-b" };
        var deliveryA = a with { OrderItemId = null, ProviderBasketItemId = a.OrderId, UnitPrice = 10m };
        var deliveryB = b with { OrderItemId = null, ProviderBasketItemId = b.OrderId, UnitPrice = 10m };
        var basket = new[] { a, deliveryA, b, deliveryB };
        var lines = basket.Select(x => CommissionSnapshotLine.Create(x.OrderId, x.BusinessId, x.OrderItemId, x.ProviderBasketItemId, x.UnitPrice, x.BusinessId == a.BusinessId ? 10m : 20m, x.Currency)).ToArray();
        var payment = Payment.Create(a.OrderId, Money.Create(220m, Currency.TRY), PaymentMethod.Card, 15m).Value!;
        Assert.True(payment.SetCommissionSnapshot(lines).IsSuccess);
        var result = SnapshotBasketAllocation.Create(payment, basket);
        Assert.True(result.IsSuccess);
        Assert.Equal(new decimal?[] { 90m, 9m, 80m, 8m }, result.Value!.Select(x => x.OriginalSellerAmount).ToArray());
        Assert.Equal(basket.Select(x => x.SubMerchantKey).ToArray(), result.Value!.Select(x => x.Merchant!.SubMerchantKey).ToArray());
        Assert.Equal(basket.Select(x => x.ProviderBasketItemId).ToArray(), result.Value!.Select(x => x.ProductId).ToArray());
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("malformed")]
    [InlineData("empty")]
    [InlineData("totals")]
    [InlineData("identity")]
    public void InvalidPersistedSnapshot_AllocationPropagatesFailure(string kind)
    {
        var (_, line) = Fixture();
        var payment = Payment.Create(line.OrderId, Money.Create(100m, Currency.TRY), PaymentMethod.Card, 10m).Value!;
        if (kind != "missing")
        {
            var snapshot = CommissionSnapshotLine.Create(
                kind == "identity" ? Guid.NewGuid() : line.OrderId,
                line.BusinessId, line.OrderItemId, line.ProviderBasketItemId,
                kind == "totals" ? 200m : 100m, 10m, Currency.TRY);
            var json = kind switch
            {
                "malformed" => "{",
                "empty" => "[]",
                _ => System.Text.Json.JsonSerializer.Serialize(new[] { snapshot })
            };
            typeof(Payment).GetProperty(nameof(Payment.CommissionSnapshotJson))!.SetValue(payment, json);
            typeof(Payment).GetProperty(nameof(Payment.CommissionSnapshotCreatedAtUtc))!.SetValue(payment, payment.CreatedAt);
        }
        var result = SnapshotBasketAllocation.Create(payment, new[] { line });
        Assert.True(result.IsFailure);
        Assert.Null(result.Value);
        Assert.Equal(kind == "missing" ? "Payment.MissingCommissionSnapshot" : "Payment.InvalidCommissionSnapshot", result.Error.Code);
    }

    private static PaymentGatewayRequest Request(PaymentGatewayItem item, decimal amount = 100m) =>
        new(Guid.NewGuid(), Guid.NewGuid(), null, PaymentGatewayPaymentType.Order, amount, "TRY", "", null!, item.Merchant!, null!, new[] { item });

    [Theory]
    [InlineData(null)]
    [InlineData("-1")]
    [InlineData("101")]
    [InlineData("90.005")]
    public void InvalidSellerAmount_IsRejected(string? value)
    {
        var item = new PaymentGatewayItem(Guid.NewGuid(), "Product", 100m, 1, new("merchant-a", 10m), value is null ? null : decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture));
        Assert.True(OrderBasketValidation.Validate(Request(item)).IsFailure);
    }

    [Fact]
    public void FinancialValidation_RejectsTotalMismatchOverflowAndMissingMerchant()
    {
        var item = new PaymentGatewayItem(Guid.NewGuid(), "Product", 100m, 1, new("merchant-a", 10m), 90m);
        Assert.True(OrderBasketValidation.Validate(Request(item)).IsSuccess);
        Assert.True(OrderBasketValidation.Validate(Request(item, 99m)).IsFailure);
        Assert.True(OrderBasketValidation.Validate(Request(item with { Price = decimal.MaxValue, Quantity = 2 })).IsFailure);
        Assert.True(OrderBasketValidation.Validate(Request(item with { Merchant = null })).IsFailure);
        Assert.True(OrderBasketValidation.Validate(Request(item) with { Currency = "invalid" }).IsFailure);
    }
}
