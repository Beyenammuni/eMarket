using eMarket.Domain.Payments;

namespace eMarket.UnitTests.Payments;

public sealed class PaymentRefundTests
{
    private static readonly DateTime Now =
        new(2026, 12, 18, 20, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void CreatePending_StoresAmountAndIdempotencyKey()
    {
        var paymentId = PaymentId.New();
        var refund = PaymentRefund.CreatePending(
            paymentId.Value, 125.50m, 3.14m, "try", "refund-request-001", Now);

        Assert.Equal(paymentId, refund.PaymentId);
        Assert.Equal(PaymentRefundStatus.Pending, refund.Status);
        Assert.Equal(125.50m, refund.Amount);
        Assert.Equal("TRY", refund.Currency);
        Assert.Equal("refund-request-001", refund.IdempotencyKey);
    }

    [Fact]
    public void MarkSucceeded_RequiresPendingAndProviderReference()
    {
        var refund = PaymentRefund.CreatePending(
            Guid.NewGuid(), 100m, 2m, "TRY", "refund-request-002", Now);

        refund.MarkSucceeded("iyzico-ref-001", Now.AddMinutes(1));

        Assert.Equal(PaymentRefundStatus.Succeeded, refund.Status);
        Assert.Equal("iyzico-ref-001", refund.ProviderReference);
        Assert.Equal(Now.AddMinutes(1), refund.CompletedAtUtc);
        Assert.Throws<InvalidOperationException>(() =>
            refund.MarkFailed("late-failure", Now.AddMinutes(2)));
    }

    [Fact]
    public void MarkFailed_StopsPendingRefundFromBeingRetriedAsNew()
    {
        var refund = PaymentRefund.CreatePending(
            Guid.NewGuid(), 50m, 1m, "TRY", "refund-request-003", Now);

        refund.MarkFailed("ProviderRejected", Now.AddMinutes(1));

        Assert.Equal(PaymentRefundStatus.Failed, refund.Status);
        Assert.Equal("ProviderRejected", refund.ErrorCode);
    }

    [Fact]
    public void CreatePending_RejectsNonUtcTimestamp()
    {
        Assert.Throws<ArgumentException>(() =>
            PaymentRefund.CreatePending(
                Guid.NewGuid(), 50m, 1m, "TRY", "refund-request-004",
                DateTime.SpecifyKind(Now, DateTimeKind.Local)));
    }
}
