using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Payments;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Promotions.Entities;
using eMarket.Domain.Promotions.Enums;
using eMarket.Domain.Promotions.ValueObjects;
using System.Text.Json;

namespace eMarket.UnitTests.Payments;

public sealed class CommissionSnapshotTests
{
    [Fact]
    public void MultiMerchantCheckout_PreservesEachMerchantSnapshot()
    {
        var a = Guid.NewGuid(); var b = Guid.NewGuid(); var product = Guid.NewGuid();
        var first = CommissionSnapshotLine.Create(a, Guid.NewGuid(), Guid.NewGuid(), product, 100m, 10m, Currency.TRY);
        var second = CommissionSnapshotLine.Create(b, Guid.NewGuid(), Guid.NewGuid(), product, 100m, 20m, Currency.TRY);
        var payment = Payment.Create(a, Money.Create(200m, Currency.TRY), PaymentMethod.Card, 15m).Value!;
        Assert.True(payment.SetCommissionSnapshot(new[] { first, second }).IsSuccess);
        Assert.Equal(30m, ReadValid(payment).Sum(x => x.CommissionAmount));
        Assert.Equal(10m, ReadValid(payment)[0].OriginalCommissionRate);
        Assert.Equal(20m, ReadValid(payment)[1].OriginalCommissionRate);
        Assert.True(payment.SetCommissionSnapshot(new[] { first with { OriginalCommissionRate = 25m }, second }).IsFailure);
        Assert.Equal(first, ReadValid(payment)[0]);
    }

    [Fact]
    public void DeliveryAndDiscountedGross_UseExistingLineRounding()
    {
        var order = Guid.NewGuid(); var merchant = Guid.NewGuid();
        var product = CommissionSnapshotLine.Create(order, merchant, Guid.NewGuid(), Guid.NewGuid(), 19.95m, 10m, Currency.TRY);
        var delivery = CommissionSnapshotLine.Create(order, merchant, null, order, 5m, 10m, Currency.TRY);
        Assert.Equal(17.96m, product.SellerAmount);
        Assert.Equal(1.99m, product.CommissionAmount);
        Assert.Equal(0.50m, delivery.CommissionAmount);
    }

    [Fact]
    public void InvalidAllocationAndLegacyPayment_AreNotSilentlyReconstructed()
    {
        var order = Guid.NewGuid();
        var payment = Payment.Create(order, Money.Create(100m, Currency.TRY), PaymentMethod.Card, 10m).Value!;
        AssertMissing(payment);
        Assert.Null(payment.CommissionSnapshotJson);
        Assert.Throws<ArgumentException>(() => CommissionSnapshotLine.Create(order, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), -1m, 10m, Currency.TRY));
        var line = CommissionSnapshotLine.Create(order, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 100m, 10m, Currency.TRY);
        Assert.True(payment.SetCommissionSnapshot(new[] { line with { CommissionAmount = -1m } }).IsFailure);
        Assert.True(payment.SetCommissionSnapshot(new[] { line, line }).IsFailure);
        Assert.Null(payment.CommissionSnapshotJson);
    }
    [Fact]
    public void MissingSnapshot_RequiresReconciliation()
    {
        var (payment, _) = CreatePaymentAndLine();
        AssertMissing(payment);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("[null]")]
    public void EmptySnapshot_IsRejected(string json)
    {
        var (payment, _) = CreatePaymentAndLine();
        LoadPersistedJson(payment, json);
        AssertInvalid(payment);
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[{}]")]
    public void MalformedSnapshot_IsRejected(string json)
    {
        var (payment, _) = CreatePaymentAndLine();
        LoadPersistedJson(payment, json);
        AssertInvalid(payment);
    }

    [Fact]
    public void DeserializedSnapshot_WithInvalidTotals_IsRejected()
    {
        var (payment, line) = CreatePaymentAndLine();
        var wrongTotal = line with { GrossAmount = 200m, CommissionAmount = 20m, SellerAmount = 180m };
        LoadPersistedJson(payment, JsonSerializer.Serialize(new[] { wrongTotal }));
        AssertInvalid(payment);
    }

    [Fact]
    public void DuplicateSnapshotLines_AreRejected()
    {
        var (payment, line) = CreatePaymentAndLine();
        var half = line with { GrossAmount = 50m, CommissionAmount = 5m, SellerAmount = 45m };
        Assert.True(payment.SetCommissionSnapshot(new[] { half, half }).IsFailure);
        LoadPersistedJson(payment, JsonSerializer.Serialize(new[] { half, half }));
        AssertInvalid(payment);
    }

    [Fact]
    public void ValidSnapshot_RemainsReadable()
    {
        var (payment, line) = CreatePaymentAndLine();
        Assert.True(payment.SetCommissionSnapshot(new[] { line }).IsSuccess);
        Assert.Equal(line, Assert.Single(ReadValid(payment)));
        Assert.True(payment.MarkAsSucceeded("iyzico", "test-payment").IsSuccess);
        Assert.Equal(line, Assert.Single(ReadValid(payment)));
    }

    [Fact]
    public void FullyDiscountedLine_FollowsActualCheckoutPricingContract()
    {
        var (payment, paidLine) = CreatePaymentAndLine();
        var product = ProductId.New();
        var promotion = PromotionItem.Create(PromotionId.New(), product, DiscountType.Percentage, 99m);
        var finalPrice = promotion.CalculateDiscountedPrice(Money.Create(0.01m, Currency.TRY));
        Assert.Equal(0m, finalPrice.Amount);
        var freeLine = CommissionSnapshotLine.Create(paidLine.OrderId, paidLine.BusinessId,
            Guid.NewGuid(), product.Value, finalPrice.Amount, 10m, Currency.TRY);
        Assert.Equal(0m, freeLine.CommissionAmount);
        Assert.Equal(0m, freeLine.SellerAmount);
        Assert.True(payment.SetCommissionSnapshot(new[] { paidLine, freeLine }).IsSuccess);
        Assert.Contains(freeLine, ReadValid(payment));
    }

    [Fact]
    public void MissingZeroValuedCurrency_IsRejectedRatherThanDefaultingToTry()
    {
        var (payment, line) = CreatePaymentAndLine();
        var json = JsonSerializer.Serialize(new[] { line }).Replace(",\"Currency\":0", "");
        LoadPersistedJson(payment, json);
        AssertInvalid(payment);
    }

    [Fact]
    public void DeserializedSnapshot_WithWrongRounding_IsRejected()
    {
        var (payment, line) = CreatePaymentAndLine();
        LoadPersistedJson(payment, JsonSerializer.Serialize(new[] { line with { OriginalCommissionRate = 20m } }));
        AssertInvalid(payment);
    }

    [Fact]
    public void SnapshotTimestamp_BeforePaymentCreation_IsRejected()
    {
        var (payment, line) = CreatePaymentAndLine();
        Assert.True(payment.SetCommissionSnapshot(new[] { line }).IsSuccess);
        SetSnapshotTimestamp(payment, payment.CreatedAt.AddTicks(-1));
        AssertInvalid(payment);
    }

    [Fact]
    public void SnapshotTimestamp_EqualToPaymentCreation_IsAccepted()
    {
        var (payment, line) = CreatePaymentAndLine();
        Assert.True(payment.SetCommissionSnapshot(new[] { line }).IsSuccess);
        SetSnapshotTimestamp(payment, payment.CreatedAt);
        Assert.Equal(line, Assert.Single(ReadValid(payment)));
    }

    [Theory]
    [InlineData(DateTimeKind.Utc)]
    [InlineData(DateTimeKind.Unspecified)]
    public void SnapshotTimestamp_AfterPaymentCreation_IsAccepted(DateTimeKind kind)
    {
        var (payment, line) = CreatePaymentAndLine();
        Assert.True(payment.SetCommissionSnapshot(new[] { line }).IsSuccess);
        SetSnapshotTimestamp(payment, DateTime.SpecifyKind(payment.CreatedAt.AddTicks(1), kind));
        Assert.Equal(line, Assert.Single(ReadValid(payment)));
    }

    [Fact]
    public void SnapshotCreation_CannotSucceedWithTimestampThatRetrievalRejects()
    {
        var (payment, line) = CreatePaymentAndLine();
        // Simulate a payment created ahead of the current clock without changing production time sources.
        typeof(Payment).GetProperty(nameof(Payment.CreatedAt))!.SetValue(payment, DateTime.MaxValue);
        var result = payment.SetCommissionSnapshot(new[] { line });
        Assert.True(result.IsFailure);
        Assert.Equal("Payment.InvalidCommissionSnapshot", result.Error.Code);
        Assert.Null(payment.CommissionSnapshotJson);
        Assert.Null(payment.CommissionSnapshotCreatedAtUtc);
        AssertMissing(payment);

        var (normalPayment, normalLine) = CreatePaymentAndLine();
        Assert.True(normalPayment.SetCommissionSnapshot(new[] { normalLine }).IsSuccess);
        Assert.Equal(normalLine, Assert.Single(ReadValid(normalPayment)));
    }

    [Fact]
    public void MissingSnapshotTimestamp_RequiresReconciliation()
    {
        var (payment, _) = CreatePaymentAndLine();
        Assert.Null(payment.CommissionSnapshotCreatedAtUtc);
        AssertMissing(payment);
    }

    [Fact]
    public void SnapshotJsonPresentWithoutTimestamp_IsRejected()
    {
        var (payment, line) = CreatePaymentAndLine();
        Assert.True(payment.SetCommissionSnapshot(new[] { line }).IsSuccess);
        SetSnapshotTimestamp(payment, null);
        AssertInvalid(payment);
    }

    [Fact]
    public void SnapshotTimestampPresentWithoutJson_IsRejected()
    {
        var (payment, _) = CreatePaymentAndLine();
        SetSnapshotTimestamp(payment, payment.CreatedAt);
        AssertInvalid(payment);
    }

    [Fact]
    public void SnapshotTimestamp_LocalKind_IsRejected()
    {
        var (payment, line) = CreatePaymentAndLine();
        Assert.True(payment.SetCommissionSnapshot(new[] { line }).IsSuccess);
        SetSnapshotTimestamp(payment, DateTime.SpecifyKind(payment.CreatedAt, DateTimeKind.Local));
        AssertInvalid(payment);
    }

    private static void SetSnapshotTimestamp(Payment payment, DateTime? timestamp) =>
        typeof(Payment).GetProperty(nameof(Payment.CommissionSnapshotCreatedAtUtc))!.SetValue(payment, timestamp);

    private static (Payment Payment, CommissionSnapshotLine Line) CreatePaymentAndLine()
    {
        var order = Guid.NewGuid();
        var payment = Payment.Create(order, Money.Create(100m, Currency.TRY), PaymentMethod.Card, 10m).Value!;
        return (payment, CommissionSnapshotLine.Create(order, Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), 100m, 10m, Currency.TRY));
    }

    // Simulate materialization of historical or corrupted database values, bypassing the setter.
    private static void LoadPersistedJson(Payment payment, string json)
    {
        typeof(Payment).GetProperty(nameof(Payment.CommissionSnapshotJson))!.SetValue(payment, json);
        typeof(Payment).GetProperty(nameof(Payment.CommissionSnapshotCreatedAtUtc))!.SetValue(payment, payment.CreatedAt);
    }

    private static IReadOnlyList<CommissionSnapshotLine> ReadValid(Payment payment)
    {
        var result = payment.GetCommissionSnapshot();
        Assert.True(result.IsSuccess);
        return result.Value!;
    }

    private static void AssertMissing(Payment payment)
    {
        var result = payment.GetCommissionSnapshot();
        Assert.True(result.IsFailure);
        Assert.Equal("Payment.MissingCommissionSnapshot", result.Error.Code);
        Assert.Null(result.Value);
    }

    private static void AssertInvalid(Payment payment)
    {
        var result = payment.GetCommissionSnapshot();
        Assert.True(result.IsFailure);
        Assert.Equal("Payment.InvalidCommissionSnapshot", result.Error.Code);
        Assert.Null(result.Value);
    }
}
