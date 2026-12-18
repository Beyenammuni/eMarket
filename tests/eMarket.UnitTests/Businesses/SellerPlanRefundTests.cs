using eMarket.Domain.Businesses.Entities;

namespace eMarket.UnitTests.Businesses;

public sealed class SellerPlanRefundTests
{
    private static readonly DateTime Now =
        new(2026, 12, 19, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void CreatePending_StoresFullRefundReservation()
    {
        var paymentId = Guid.NewGuid();

        var refund = SellerPlanRefund.CreatePending(
            paymentId, 499m, "try", "seller-pro-refund-001", Now);

        Assert.Equal(paymentId, refund.SellerPlanPaymentId);
        Assert.Equal(499m, refund.Amount);
        Assert.Equal("TRY", refund.Currency);
        Assert.Equal(SellerPlanRefundStatus.Pending, refund.Status);
        Assert.Equal("seller-pro-refund-001", refund.IdempotencyKey);
    }

    [Fact]
    public void MarkSucceeded_RequiresProviderReferenceAndPendingState()
    {
        var refund = SellerPlanRefund.CreatePending(
            Guid.NewGuid(), 499m, "TRY", "seller-pro-refund-002", Now);

        refund.MarkSucceeded("iyzico-ref-002", Now.AddMinutes(1));

        Assert.Equal(SellerPlanRefundStatus.Succeeded, refund.Status);
        Assert.Equal("iyzico-ref-002", refund.ProviderReference);
        Assert.Equal(Now.AddMinutes(1), refund.CompletedAtUtc);
        Assert.Throws<InvalidOperationException>(() =>
            refund.MarkFailed("late-failure", Now.AddMinutes(2)));
    }

    [Fact]
    public void MarkFailed_RecordsDefinitiveProviderFailure()
    {
        var refund = SellerPlanRefund.CreatePending(
            Guid.NewGuid(), 499m, "TRY", "seller-pro-refund-003", Now);

        refund.MarkFailed("ProviderRejected", Now.AddMinutes(1));

        Assert.Equal(SellerPlanRefundStatus.Failed, refund.Status);
        Assert.Equal("ProviderRejected", refund.ErrorCode);
    }

    [Fact]
    public void CreatePending_RejectsNonUtcTimestamp()
    {
        Assert.Throws<ArgumentException>(() =>
            SellerPlanRefund.CreatePending(
                Guid.NewGuid(), 499m, "TRY", "seller-pro-refund-004",
                DateTime.SpecifyKind(Now, DateTimeKind.Local)));
    }
}
