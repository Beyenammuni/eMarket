using eMarket.Domain.Revenue;

namespace eMarket.UnitTests.Revenue;

public sealed class PlatformRevenueLedgerEntryTests
{
    private static readonly DateTime Now =
        new(2026, 12, 18, 18, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Recognize_StoresRevenueSourceAndIdempotencyKey()
    {
        var sourceId = Guid.NewGuid();

        var entry = PlatformRevenueLedgerEntry.Recognize(
            PlatformRevenueCategory.B2CMarketplaceCommission,
            "Payment",
            sourceId,
            Guid.NewGuid(),
            1000m,
            75m,
            "try",
            $"B2C:PAYMENT:{sourceId:N}",
            "iyzico",
            "provider-payment-123",
            Now);

        Assert.Equal(PlatformRevenueEntryKind.Recognition, entry.Kind);
        Assert.Equal(1000m, entry.GrossTransactionAmount);
        Assert.Equal(75m, entry.PlatformRevenueAmount);
        Assert.Equal("TRY", entry.Currency);
        Assert.Equal(sourceId, entry.SourceId);
        Assert.Equal("provider-payment-123", entry.ProviderReference);
    }

    [Fact]
    public void Reverse_CreatesSeparateCompensatingEntry()
    {
        var original = PlatformRevenueLedgerEntry.Recognize(
            PlatformRevenueCategory.SellerProSubscription,
            "SellerPlanPayment",
            Guid.NewGuid(),
            Guid.NewGuid(),
            499m,
            499m,
            "TRY",
            "PRO:PAYMENT:1",
            "iyzico",
            "provider-payment-1",
            Now);

        var reversal = PlatformRevenueLedgerEntry.Reverse(
            original,
            199m,
            199m,
            "PRO:REFUND:1",
            "provider-refund-1",
            Now.AddHours(1));

        Assert.Equal(PlatformRevenueEntryKind.Reversal, reversal.Kind);
        Assert.Equal(original.Id, reversal.OriginalEntryId);
        Assert.Equal(199m, reversal.PlatformRevenueAmount);
        Assert.Equal(original.SourceId, reversal.SourceId);
        Assert.NotEqual(original.Id, reversal.Id);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(100, 101)]
    public void Recognize_RejectsInvalidRevenue(double gross, double revenue)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PlatformRevenueLedgerEntry.Recognize(
                PlatformRevenueCategory.B2CMarketplaceCommission,
                "Payment",
                Guid.NewGuid(),
                null,
                (decimal)gross,
                (decimal)revenue,
                "TRY",
                Guid.NewGuid().ToString("N"),
                "iyzico",
                null,
                Now));
    }

    [Fact]
    public void Recognize_RequiresUtcTimestamp()
    {
        Assert.Throws<ArgumentException>(() =>
            PlatformRevenueLedgerEntry.Recognize(
                PlatformRevenueCategory.SellerProSubscription,
                "SellerPlanPayment",
                Guid.NewGuid(),
                Guid.NewGuid(),
                499m,
                499m,
                "TRY",
                "PRO:PAYMENT:2",
                "iyzico",
                null,
                DateTime.SpecifyKind(Now, DateTimeKind.Local)));
    }
}
