namespace eMarket.Application.AI.Merchant;

/// <summary>
/// Conservatively groups sampled zero-sellable inventory observations. This does not
/// claim that stock was continuously unavailable between samples and never estimates
/// latent demand. Demand recovery requires separately recorded unfulfilled-demand events.
/// </summary>
public static class MerchantStockoutIntervalReconstructor
{
    public static IReadOnlyList<MerchantStockoutSampledInterval> Reconstruct(
        IReadOnlyCollection<MerchantAvailabilitySample> samples,
        DateTime asOfUtc,
        TimeSpan maximumSampleGap)
    {
        ArgumentNullException.ThrowIfNull(samples);
        if (asOfUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("The as-of timestamp must be UTC.", nameof(asOfUtc));
        if (maximumSampleGap <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(maximumSampleGap));

        if (samples.Any(sample =>
                sample.ProductId == Guid.Empty ||
                sample.VariantId == Guid.Empty ||
                sample.CapturedAtUtc.Kind != DateTimeKind.Utc ||
                sample.CapturedAtUtc > asOfUtc ||
                sample.SellableUnits < 0))
        {
            throw new ArgumentException("Availability samples contain an invalid identity, timestamp, or sellable quantity.", nameof(samples));
        }

        var result = new List<MerchantStockoutSampledInterval>();
        foreach (var group in samples
                     .GroupBy(sample => (sample.ProductId, sample.VariantId))
                     .OrderBy(group => group.Key.ProductId)
                     .ThenBy(group => group.Key.VariantId))
        {
            var ordered = group.OrderBy(sample => sample.CapturedAtUtc).ToArray();
            if (ordered.GroupBy(sample => sample.CapturedAtUtc).Any(day => day.Count() > 1))
                throw new ArgumentException("A product/variant cannot have duplicate samples at the same timestamp.", nameof(samples));

            var zeroSamples = new List<MerchantAvailabilitySample>();
            for (var index = 0; index < ordered.Length; index++)
            {
                var current = ordered[index];
                if (current.SellableUnits > 0)
                {
                    if (zeroSamples.Count > 0)
                    {
                        var gap = current.CapturedAtUtc - zeroSamples[^1].CapturedAtUtc;
                        var recovery = gap <= maximumSampleGap ? current.CapturedAtUtc : (DateTime?)null;
                        result.Add(CreateInterval(group.Key, zeroSamples, recovery, maximumSampleGap));
                        zeroSamples.Clear();
                    }
                    continue;
                }

                if (zeroSamples.Count > 0 &&
                    current.CapturedAtUtc - zeroSamples[^1].CapturedAtUtc > maximumSampleGap)
                {
                    result.Add(CreateInterval(group.Key, zeroSamples, null, maximumSampleGap));
                    zeroSamples.Clear();
                }

                zeroSamples.Add(current);
            }

            if (zeroSamples.Count > 0)
                result.Add(CreateInterval(group.Key, zeroSamples, null, maximumSampleGap));
        }

        return result
            .OrderBy(interval => interval.FirstZeroObservedAtUtc)
            .ThenBy(interval => interval.ProductId)
            .ThenBy(interval => interval.VariantId)
            .ToArray();
    }

    private static MerchantStockoutSampledInterval CreateInterval(
        (Guid ProductId, Guid? VariantId) key,
        IReadOnlyList<MerchantAvailabilitySample> samples,
        DateTime? recoveryObservedAtUtc,
        TimeSpan maximumSampleGap)
    {
        var first = samples[0].CapturedAtUtc;
        var last = samples[^1].CapturedAtUtc;
        var maxObservedGap = samples.Zip(samples.Skip(1),
                (previous, next) => next.CapturedAtUtc - previous.CapturedAtUtc)
            .DefaultIfEmpty(TimeSpan.Zero)
            .Max();

        return new MerchantStockoutSampledInterval(
            key.ProductId,
            key.VariantId,
            first,
            last,
            recoveryObservedAtUtc,
            samples.Count,
            last - first,
            maxObservedGap,
            recoveryObservedAtUtc.HasValue && maxObservedGap <= maximumSampleGap,
            "SampledAvailabilityOnly");
    }
}

public sealed record MerchantAvailabilitySample(
    Guid ProductId,
    Guid? VariantId,
    DateTime CapturedAtUtc,
    int SellableUnits);

public sealed record MerchantStockoutSampledInterval(
    Guid ProductId,
    Guid? VariantId,
    DateTime FirstZeroObservedAtUtc,
    DateTime LastZeroObservedAtUtc,
    DateTime? RecoveryObservedAtUtc,
    int ZeroAvailabilitySampleCount,
    TimeSpan ObservedZeroSampleSpan,
    TimeSpan MaximumGapBetweenZeroSamples,
    bool HasNearbyRecoveryObservation,
    string EvidenceType);
