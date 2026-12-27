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
        // Sample SD is centred on the 28-day mean (4), not the recent 7-day
        // level override (10): sqrt(336 / 27) = 3.528.
        Assert.Equal(3.528m, result.DailyDemandStandardDeviation);
        Assert.True(result.SafetyStockUnits > 0);
    }

    [Fact]
    public void Calculate_UsesZeroVarianceForConstantDemand()
    {
        var samples = Enumerable.Range(0, 28)
            .Select(offset => new ReplenishmentDemandSample(new DateOnly(2026, 11, 1).AddDays(offset), 5))
            .ToArray();
        var result = MerchantReplenishmentCalculator.Calculate(samples, 95, 14, 0, 0, 100);
        Assert.Equal(5m, result.AverageDailyDemand);
        Assert.Equal(0m, result.DailyDemandStandardDeviation);
        Assert.Equal(0, result.SafetyStockUnits);
        Assert.Equal(70m, result.LeadTimeDemand);
    }

    [Theory]
    [InlineData("intermittent")]
    [InlineData("increasing")]
    [InlineData("decreasing")]
    [InlineData("outlier")]
    public void Calculate_UsesSampleDeviationAcrossDemandShapes(string shape)
    {
        var values = shape switch
        {
            "intermittent" => Enumerable.Range(0, 28).Select(i => i % 7 == 6 ? 8 : 0).ToArray(),
            "increasing" => Enumerable.Range(1, 28).ToArray(),
            "decreasing" => Enumerable.Range(1, 28).Select(i => 29 - i).ToArray(),
            "outlier" => Enumerable.Range(0, 28).Select(i => i == 13 ? 100 : 3).ToArray(),
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        };
        var samples = values.Select((value, index) =>
            new ReplenishmentDemandSample(new DateOnly(2026, 11, 1).AddDays(index), value)).ToArray();
        var mean = values.Average(x => (decimal)x);
        var expectedSd = (decimal)Math.Sqrt((double)(
            values.Sum(x => ((decimal)x - mean) * ((decimal)x - mean)) / (values.Length - 1)));
        var result = MerchantReplenishmentCalculator.Calculate(samples, 95, 10, 0, 0, 1000);
        Assert.Equal(decimal.Round(expectedSd, 3), result.DailyDemandStandardDeviation);
    }

    [Fact]
    public void Calculate_RejectsMissingObservationInsteadOfTreatingItAsZero()
    {
        var samples = Enumerable.Range(0, 28)
            .Select(offset => new ReplenishmentDemandSample(
                new DateOnly(2026, 11, 1).AddDays(offset), offset == 10 ? null : 2))
            .ToArray();
        Assert.Throws<ArgumentException>(() =>
            MerchantReplenishmentCalculator.Calculate(samples, 95, 5, 0, 0, 100));
    }

    [Fact]
    public void Calculate_HandlesLongSupplierLeadTimeWithoutChangingDemandLevel()
    {
        var samples = Enumerable.Range(0, 28)
            .Select(offset => new ReplenishmentDemandSample(new DateOnly(2026, 11, 1).AddDays(offset), 4))
            .ToArray();
        var result = MerchantReplenishmentCalculator.Calculate(samples, 95, 180, 0, 0, 1000);
        Assert.Equal(4m, result.AverageDailyDemand);
        Assert.Equal(720m, result.LeadTimeDemand);
        Assert.Equal(0m, result.DailyDemandStandardDeviation);
        Assert.Equal(0, result.SafetyStockUnits);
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
