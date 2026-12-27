using eMarket.Application.AI.DecisionEngine;

namespace eMarket.UnitTests.AI;

public sealed class MerchantReplenishmentCalculatorTests
{
    [Theory]
    [InlineData(90, 1)]
    [InlineData(95, 2)]
    [InlineData(97, 3)]
    [InlineData(99, 4)]
    public void Calculate_UsesConfiguredServiceLevelAndLeadTime(int serviceLevel, int leadTime)
    {
        var samples = Enumerable.Range(0, 28)
            .Select(offset => new ReplenishmentDemandSample(
                new DateOnly(2026, 11, 1).AddDays(offset), offset % 2 == 0 ? 10 : 0))
            .ToArray();

        var result = MerchantReplenishmentCalculator.Calculate(
            samples, serviceLevel, leadTime, 0, 0, 100);

        Assert.Equal(serviceLevel, result.ServiceLevelPercent);
        Assert.Equal(leadTime, result.LeadTimeDays);
        Assert.True(result.SafetyStockUnits > 0);
        Assert.True(result.ReorderPointUnits >= result.SafetyStockUnits);
        Assert.Equal(result.ReorderPointUnits, result.SuggestedOrderUnits);
    }

    [Fact]
    public void Calculate_AddsAcceptedInboundToInventoryPositionBeforeSuggestingOrder()
    {
        var samples = Enumerable.Range(0, 28)
            .Select(offset => new ReplenishmentDemandSample(
                new DateOnly(2026, 11, 1).AddDays(offset), 4))
            .ToArray();

        var withoutInbound = MerchantReplenishmentCalculator.Calculate(samples, 95, 3, 2, 0, 100);
        var withInbound = MerchantReplenishmentCalculator.Calculate(samples, 95, 3, 2, 5, 100);

        Assert.Equal(5, withInbound.AcceptedInboundUnits);
        Assert.Equal(withoutInbound.SuggestedOrderUnits - 5, withInbound.SuggestedOrderUnits);
    }

    [Fact]
    public void Calculate_RoundsToMinimumAndOrderMultipleAndReportsCapacityShortfall()
    {
        var samples = Enumerable.Range(0, 28)
            .Select(offset => new ReplenishmentDemandSample(
                new DateOnly(2026, 11, 1).AddDays(offset), 2))
            .ToArray();

        var result = MerchantReplenishmentCalculator.Calculate(
            samples, 95, 5, 0, 0, 10, minimumOrderQuantity: 5, orderMultipleUnits: 4);

        Assert.True(result.SuggestedOrderUnits >= result.ReorderPointUnits);
        Assert.Equal(0, result.SuggestedOrderUnits % 4);
        Assert.Equal(5, result.MinimumOrderQuantity);
        Assert.Equal(4, result.OrderMultipleUnits);
        Assert.Equal(Math.Max(0, result.SuggestedOrderUnits - 10), result.SupplierCapacityShortfallUnits);
        Assert.Equal(result.SupplierCapacityShortfallUnits == 0, result.SupplierCanFulfilSuggestion);
    }

    [Fact]
    public void Calculate_RejectsUnsupportedServiceLevelAndInsufficientHistory()
    {
        var completeSamples = Enumerable.Range(0, 28)
            .Select(offset => new ReplenishmentDemandSample(
                new DateOnly(2026, 11, 1).AddDays(offset), 2))
            .ToArray();
        var shortSamples = completeSamples.Take(10).ToArray();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MerchantReplenishmentCalculator.Calculate(completeSamples, 92, 2, 0, 0, 10));
        Assert.Throws<ArgumentException>(() =>
            MerchantReplenishmentCalculator.Calculate(shortSamples, 95, 2, 0, 0, 10));
    }

    [Fact]
    public void Calculate_RejectsNonConsecutiveCalendarSamples()
    {
        var samples = Enumerable.Range(0, 14)
            .Select(offset => new ReplenishmentDemandSample(
                new DateOnly(2026, 11, 1).AddDays(offset < 7 ? offset : offset + 1), 2))
            .ToArray();

        Assert.Throws<ArgumentException>(() =>
            MerchantReplenishmentCalculator.Calculate(samples, 95, 2, 0, 0, 10));
    }

    [Fact]
    public void Calculate_RejectsNegativeDailyDemand()
    {
        var samples = Enumerable.Range(0, 14)
            .Select(offset => new ReplenishmentDemandSample(
                new DateOnly(2026, 11, 1).AddDays(offset), offset == 4 ? -1 : 2))
            .ToArray();

        Assert.Throws<ArgumentException>(() =>
            MerchantReplenishmentCalculator.Calculate(samples, 95, 2, 0, 0, 10));
    }

    [Fact]
    public void Calculate_UsesRecentMovingAverageOverrideAndLookbackVariability()
    {
        var samples = Enumerable.Range(0, 28)
            .Select(offset => new ReplenishmentDemandSample(
                new DateOnly(2026, 11, 1).AddDays(offset), offset < 21 ? 2 : 10))
            .ToArray();

        var result = MerchantReplenishmentCalculator.Calculate(
            samples, 95, 3, 0, 0, 100,
            averageDailyDemandOverride: 10m);

        Assert.Equal(10m, result.AverageDailyDemand);
        Assert.Equal(30m, result.LeadTimeDemand);
        Assert.True(result.DailyDemandStandardDeviation > 0m);
        Assert.True(result.SafetyStockUnits > 0);
    }

    [Fact]
    public void Calculate_UsesZeroSafetyStockWhenLeadTimeIsZero()
    {
        var samples = Enumerable.Range(0, 28)
            .Select(offset => new ReplenishmentDemandSample(
                new DateOnly(2026, 11, 1).AddDays(offset), offset % 2))
            .ToArray();

        var result = MerchantReplenishmentCalculator.Calculate(samples, 95, 0, 0, 0, 10);

        Assert.Equal(0, result.LeadTimeDemand);
        Assert.Equal(0, result.SafetyStockUnits);
        Assert.Equal(0, result.ReorderPointUnits);
        Assert.Equal(0, result.SuggestedOrderUnits);
    }
}
