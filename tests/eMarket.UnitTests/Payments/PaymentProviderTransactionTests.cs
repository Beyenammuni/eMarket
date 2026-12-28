using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Payments;

namespace eMarket.UnitTests.Payments;

public sealed class PaymentProviderTransactionTests
{
    [Fact]
    public void SetProviderTransactions_PersistsAndReturnsItemReferences()
    {
        var payment = Payment.Create(
            Guid.NewGuid(),
            Money.Create(150m, Currency.TRY),
            PaymentMethod.Card,
            10m).Value;

        var references = new[]
        {
            new PaymentTransactionReference("product-a", "iyzico-tx-a", 100m, 100m),
            new PaymentTransactionReference("product-b", "iyzico-tx-b", 50m, 50m)
        };

        var result = payment.SetProviderTransactions(references);

        Assert.False(result.IsFailure);
        Assert.Equal(references, payment.GetProviderTransactions());
    }

    [Fact]
    public void SetProviderTransactions_RejectsTotalsThatDoNotMatchPayment()
    {
        var payment = Payment.Create(
            Guid.NewGuid(),
            Money.Create(150m, Currency.TRY),
            PaymentMethod.Card,
            10m).Value;

        var result = payment.SetProviderTransactions(
        [
            new PaymentTransactionReference("product-a", "iyzico-tx-a", 100m, 100m)
        ]);

        Assert.True(result.IsFailure);
        Assert.Empty(payment.GetProviderTransactions());
    }

    [Fact]
    public void SetProviderTransactions_RejectsDuplicateProviderTransactionIds()
    {
        var payment = Payment.Create(
            Guid.NewGuid(),
            Money.Create(150m, Currency.TRY),
            PaymentMethod.Card,
            10m).Value;

        var result = payment.SetProviderTransactions(
        [
            new PaymentTransactionReference("product-a", "duplicate", 100m, 100m),
            new PaymentTransactionReference("product-b", "duplicate", 50m, 50m)
        ]);

        Assert.True(result.IsFailure);
    }


    [Fact]
    public void RecordVerificationAttempt_UpdatesRetryTimestampForPendingPayment()
    {
        var payment = Payment.Create(
            Guid.NewGuid(),
            Money.Create(100m, Currency.TRY),
            PaymentMethod.Card,
            10m).Value;
        var attemptedAt = new DateTime(2026, 12, 28, 12, 30, 0, DateTimeKind.Utc);

        var result = payment.RecordVerificationAttempt(attemptedAt);

        Assert.True(result.IsSuccess);
        Assert.Equal(attemptedAt, payment.UpdatedAt);
    }

    [Fact]
    public void RecordVerificationAttempt_RejectsTerminalPayment()
    {
        var payment = Payment.Create(
            Guid.NewGuid(),
            Money.Create(100m, Currency.TRY),
            PaymentMethod.Card,
            10m).Value;
        Assert.True(payment.MarkAsFailed().IsSuccess);

        var result = payment.RecordVerificationAttempt(DateTime.UtcNow);

        Assert.True(result.IsFailure);
    }

    [Fact]
    public void SetProviderTransactions_CannotChangeAfterPaymentSucceeds()
    {
        var payment = Payment.Create(
            Guid.NewGuid(),
            Money.Create(100m, Currency.TRY),
            PaymentMethod.Card,
            10m).Value;

        Assert.False(payment.MarkAsSucceeded("iyzico", "provider-payment-id").IsFailure);

        var result = payment.SetProviderTransactions(
        [
            new PaymentTransactionReference("product-a", "iyzico-tx-a", 100m, 100m)
        ]);

        Assert.True(result.IsFailure);
    }
}
