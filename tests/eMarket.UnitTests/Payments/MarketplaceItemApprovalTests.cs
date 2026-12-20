using Microsoft.EntityFrameworkCore;
using eMarket.Domain.Payments;

namespace eMarket.UnitTests.Payments;

public sealed class MarketplaceItemApprovalTests
{
    private static readonly DateTime Now =
        new(2026, 12, 20, 18, 0, 0, DateTimeKind.Utc);

    private static MarketplaceItemApproval Create()
        => MarketplaceItemApproval.CreatePending(
            Guid.NewGuid(),
            "basket-item-01",
            "iyzico-transaction-01",
            "payment-conversation-01",
            Now);

    [Fact]
    public void TryStart_ClaimsPendingApprovalOnlyOnce()
    {
        var approval = Create();

        Assert.True(approval.TryStart(Now.AddSeconds(1)));
        Assert.False(approval.TryStart(Now.AddSeconds(2)));
        Assert.Equal(MarketplaceItemApprovalStatus.Processing, approval.Status);
        Assert.Equal(1, approval.AttemptCount);
    }

    [Fact]
    public void MarkSucceeded_CompletesProcessingApprovalAndPreventsReplay()
    {
        var approval = Create();
        approval.TryStart(Now.AddSeconds(1));

        approval.MarkSucceeded(Now.AddSeconds(2));

        Assert.Equal(MarketplaceItemApprovalStatus.Succeeded, approval.Status);
        Assert.Equal(Now.AddSeconds(2), approval.CompletedAtUtc);
        Assert.False(approval.TryStart(Now.AddMinutes(1)));
        Assert.Throws<InvalidOperationException>(() =>
            approval.MarkSucceeded(Now.AddMinutes(2)));
    }

    [Fact]
    public void MarkUnknown_ModelsLostProviderResponseAndMustNotBeRetried()
    {
        var approval = Create();
        approval.TryStart(Now.AddSeconds(1));

        // A timeout may happen after iyzico accepted the request.
        approval.MarkUnknown("Provider response timed out.", Now.AddSeconds(30));

        Assert.Equal(MarketplaceItemApprovalStatus.Unknown, approval.Status);
        Assert.Null(approval.CompletedAtUtc);
        Assert.False(approval.TryStart(Now.AddMinutes(1)));
        Assert.Throws<InvalidOperationException>(() =>
            approval.MarkSucceeded(Now.AddMinutes(2)));
    }

    [Fact]
    public void MarkFailed_RecordsDefinitiveProviderRejectionWithoutAutomaticRetry()
    {
        var approval = Create();
        approval.TryStart(Now.AddSeconds(1));

        approval.MarkFailed("Provider rejected approval.", Now.AddSeconds(2));

        Assert.Equal(MarketplaceItemApprovalStatus.Failed, approval.Status);
        Assert.Equal("Provider rejected approval.", approval.LastError);
        Assert.Equal(Now.AddSeconds(2), approval.CompletedAtUtc);
        Assert.False(approval.TryStart(Now.AddMinutes(1)));
    }

    [Fact]
    public void ResolveUnknownFromProviderEvidence_RecordsAuditedTerminalOutcome()
    {
        var approval = Create();
        approval.TryStart(Now.AddSeconds(1));
        approval.MarkUnknown("Provider timeout.", Now.AddSeconds(2));

        approval.ResolveUnknownFromProviderEvidence(
            providerConfirmedApproved: true,
            providerReference: "iyzico-dashboard-case-123",
            note: "Verified as approved in iyzico Marketplace transaction details.",
            administratorUserId: Guid.NewGuid(),
            nowUtc: Now.AddMinutes(1));

        Assert.Equal(MarketplaceItemApprovalStatus.Succeeded, approval.Status);
        Assert.Equal("iyzico-dashboard-case-123", approval.ReconciliationReference);
        Assert.NotNull(approval.ReconciledByUserId);
        Assert.Equal(Now.AddMinutes(1), approval.ReconciledAtUtc);
        Assert.False(approval.TryStart(Now.AddMinutes(2)));
    }

    [Fact]
    public void ResolveUnknownFromProviderEvidence_RejectsNonUnknownAndMissingEvidence()
    {
        var pending = Create();
        Assert.Throws<InvalidOperationException>(() =>
            pending.ResolveUnknownFromProviderEvidence(
                true, "provider-ref", "verified", Guid.NewGuid(), Now.AddMinutes(1)));

        var unknown = Create();
        unknown.TryStart(Now.AddSeconds(1));
        unknown.MarkUnknown("Timeout.", Now.AddSeconds(2));

        Assert.Throws<ArgumentException>(() =>
            unknown.ResolveUnknownFromProviderEvidence(
                true, " ", "verified", Guid.NewGuid(), Now.AddMinutes(1)));
    }

    [Fact]
    public void CreatePending_RejectsMissingProviderTransactionId()
    {
        Assert.Throws<ArgumentException>(() =>
            MarketplaceItemApproval.CreatePending(
                Guid.NewGuid(),
                "basket-item-01",
                " ",
                "conversation-01",
                Now));
    }

    [Fact]
    public void CreatePending_RequiresUtcTimestamp()
    {
        Assert.Throws<ArgumentException>(() =>
            MarketplaceItemApproval.CreatePending(
                Guid.NewGuid(),
                "basket-item-01",
                "transaction-01",
                "conversation-01",
                DateTime.SpecifyKind(Now, DateTimeKind.Local)));
    }

    [Fact]
    public void EfModel_EnforcesUniqueProviderTransactionId()
    {
        var options = new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<
            eMarket.Infrastructure.Persistence.AppDbContext>()
            .UseSqlServer(
                "Server=localhost;Database=MarketplaceApprovalModel;User Id=sa;Password=Test_password_123!;TrustServerCertificate=True")
            .Options;

        using var context = new eMarket.Infrastructure.Persistence.AppDbContext(options);
        var entity = context.Model.FindEntityType(typeof(MarketplaceItemApproval));

        Assert.NotNull(entity);
        var transactionIndex = entity.GetIndexes().SingleOrDefault(index =>
            index.Properties.Count == 1 &&
            index.Properties[0].Name == nameof(MarketplaceItemApproval.PaymentTransactionId));

        Assert.NotNull(transactionIndex);
        Assert.True(transactionIndex.IsUnique);
    }
}
