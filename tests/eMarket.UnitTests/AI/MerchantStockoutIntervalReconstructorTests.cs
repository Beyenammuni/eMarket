using eMarket.Application.AI.Merchant;

namespace eMarket.UnitTests.AI;

public sealed class MerchantStockoutIntervalReconstructorTests
{
    [Fact]
    public void Reconstruct_groups_zero_samples_and_marks_nearby_positive_sample_as_recovery()
    {
        var productId = Guid.NewGuid();
        var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
        var samples = new[]
        {
            new MerchantAvailabilitySample(productId, null, start, 0),
            new MerchantAvailabilitySample(productId, null, start.AddHours(1), 0),
            new MerchantAvailabilitySample(productId, null, start.AddHours(2), 4)
        };

        var result = MerchantStockoutIntervalReconstructor.Reconstruct(
            samples, start.AddHours(2), TimeSpan.FromHours(2));

        var interval = Assert.Single(result);
        Assert.Equal(start, interval.FirstZeroObservedAtUtc);
        Assert.Equal(start.AddHours(1), interval.LastZeroObservedAtUtc);
        Assert.Equal(start.AddHours(2), interval.RecoveryObservedAtUtc);
        Assert.Equal(2, interval.ZeroAvailabilitySampleCount);
        Assert.Equal(TimeSpan.FromHours(1), interval.ObservedZeroSampleSpan);
        Assert.True(interval.HasNearbyRecoveryObservation);
        Assert.Equal("SampledAvailabilityOnly", interval.EvidenceType);
    }

    [Fact]
    public void Reconstruct_does_not_bridge_a_gap_larger_than_the_configured_limit()
    {
        var productId = Guid.NewGuid();
        var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
        var samples = new[]
        {
            new MerchantAvailabilitySample(productId, null, start, 0),
            new MerchantAvailabilitySample(productId, null, start.AddHours(8), 3)
        };

        var result = MerchantStockoutIntervalReconstructor.Reconstruct(
            samples, start.AddHours(8), TimeSpan.FromHours(2));

        var interval = Assert.Single(result);
        Assert.Null(interval.RecoveryObservedAtUtc);
        Assert.False(interval.HasNearbyRecoveryObservation);
        Assert.Equal(1, interval.ZeroAvailabilitySampleCount);
    }

    [Fact]
    public void Reconstruct_keeps_product_variants_as_separate_evidence_series()
    {
        var productId = Guid.NewGuid();
        var variantA = Guid.NewGuid();
        var variantB = Guid.NewGuid();
        var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
        var samples = new[]
        {
            new MerchantAvailabilitySample(productId, variantA, start, 0),
            new MerchantAvailabilitySample(productId, variantA, start.AddHours(1), 2),
            new MerchantAvailabilitySample(productId, variantB, start, 5)
        };

        var result = MerchantStockoutIntervalReconstructor.Reconstruct(
            samples, start.AddHours(1), TimeSpan.FromHours(2));

        var interval = Assert.Single(result);
        Assert.Equal(variantA, interval.VariantId);
    }

    [Fact]
    public void Reconstruct_rejects_duplicate_timestamps_for_same_product_variant()
    {
        var productId = Guid.NewGuid();
        var start = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
        var samples = new[]
        {
            new MerchantAvailabilitySample(productId, null, start, 0),
            new MerchantAvailabilitySample(productId, null, start, 1)
        };

        Assert.Throws<ArgumentException>(() =>
            MerchantStockoutIntervalReconstructor.Reconstruct(
                samples, start, TimeSpan.FromHours(1)));
    }

    [Fact]
    public void Reconstruct_rejects_future_or_non_utc_samples()
    {
        var productId = Guid.NewGuid();
        var asOf = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);
        var future = new[]
        {
            new MerchantAvailabilitySample(productId, null, asOf.AddMinutes(1), 0)
        };
        var localTime = new[]
        {
            new MerchantAvailabilitySample(productId, null, DateTime.SpecifyKind(asOf, DateTimeKind.Local), 0)
        };

        Assert.Throws<ArgumentException>(() =>
            MerchantStockoutIntervalReconstructor.Reconstruct(future, asOf, TimeSpan.FromHours(1)));
        Assert.Throws<ArgumentException>(() =>
            MerchantStockoutIntervalReconstructor.Reconstruct(localTime, asOf, TimeSpan.FromHours(1)));
    }
}
