using eMarket.Application.AI.DecisionEngine;

namespace eMarket.UnitTests.AI;

public sealed class MerchantReplenishmentSensitivityTests
{
    [Fact]
    public void Calculate_IncreasingLeadTimeDoesNotReduceReorderPointOrCapacityShortfall()
    {
        var samples = CreateConstantDemand(4);
        var threeDays = MerchantReplenishmentCalculator.Calculate(
            samples, 95, 3, eligibleOnHandUnits: 8, acceptedInboundUnits: 8,
            supplierAvailableUnits: 9, minimumOrderQuantity: 12, orderMultipleUnits: 5);
        var fiveDays = MerchantReplenishmentCalculator.Calculate(
            samples, 95, 5, eligibleOnHandUnits: 8, acceptedInboundUnits: 8,
            supplierAvailableUnits: 9, minimumOrderQuantity: 12, orderMultipleUnits: 5);
        var sevenDays = MerchantReplenishmentCalculator.Calculate(
            samples, 95, 7, eligibleOnHandUnits: 8, acceptedInboundUnits: 8,
            supplierAvailableUnits: 9, minimumOrderQuantity: 12, orderMultipleUnits: 5);

        Assert.Equal(12, threeDays.ReorderPointUnits);
        Assert.Equal(0, threeDays.SuggestedOrderUnits);
        Assert.Equal(20, fiveDays.ReorderPointUnits);
        Assert.Equal(15, fiveDays.SuggestedOrderUnits);
        Assert.Equal(6, fiveDays.SupplierCapacityShortfallUnits);
        Assert.Equal(28, sevenDays.ReorderPointUnits);
        Assert.Equal(15, sevenDays.SuggestedOrderUnits);
        Assert.Equal(6, sevenDays.SupplierCapacityShortfallUnits);
    }

    [Fact]
    public void Calculate_IncreasingServiceLevelDoesNotReduceSafetyStockOrReorderPoint()
    {
        var samples = CreateAlternatingDemand(8);
        var results = new[] { 90, 95, 97, 99 }
            .Select(level => MerchantReplenishmentCalculator.Calculate(
                samples, level, 5, eligibleOnHandUnits: 8, acceptedInboundUnits: 8,
                supplierAvailableUnits: 9, minimumOrderQuantity: 12, orderMultipleUnits: 5))
            .ToArray();

        Assert.Equal(new[] { 12, 15, 18, 22 }, results.Select(x => x.SafetyStockUnits));
        Assert.Equal(new[] { 32, 35, 38, 42 }, results.Select(x => x.ReorderPointUnits));
        Assert.Equal(new[] { 20, 20, 25, 30 }, results.Select(x => x.SuggestedOrderUnits));
        Assert.Equal(new[] { 11, 11, 16, 21 }, results.Select(x => x.SupplierCapacityShortfallUnits));
    }

    [Fact]
    public void Calculate_IncreasingDemandLevelDoesNotReduceReorderPoint()
    {
        var low = MerchantReplenishmentCalculator.Calculate(
            CreateAlternatingDemand(8), 95, 5, 8, 8, 9, 12, 5);
        var medium = MerchantReplenishmentCalculator.Calculate(
            CreateAlternatingDemand(10), 95, 5, 8, 8, 9, 12, 5);
        var high = MerchantReplenishmentCalculator.Calculate(
            CreateAlternatingDemand(12), 95, 5, 8, 8, 9, 12, 5);

        Assert.Equal(new[] { 35, 44, 53 },
            new[] { low.ReorderPointUnits, medium.ReorderPointUnits, high.ReorderPointUnits });
        Assert.True(low.SuggestedOrderUnits <= medium.SuggestedOrderUnits);
        Assert.True(medium.SuggestedOrderUnits <= high.SuggestedOrderUnits);
    }

    [Fact]
    public void CalibrationGate_RequiresCompleteMerchantDailyObservations()
    {
        var withoutCompleteCoverage = MerchantForecastCalibrationGate.Evaluate(
            evaluationWindows: 6,
            movingAverageDailyWapePercent: 8m,
            naiveDailyWapePercent: 12m,
            seasonalNaiveDailyWapePercent: 12m,
            hasCompleteDailyObservations: false);
        var withCompleteCoverage = MerchantForecastCalibrationGate.Evaluate(
            evaluationWindows: 6,
            movingAverageDailyWapePercent: 8m,
            naiveDailyWapePercent: 12m,
            seasonalNaiveDailyWapePercent: 12m,
            hasCompleteDailyObservations: true);

        Assert.False(withoutCompleteCoverage.CanCreatePurchaseOrder);
        Assert.Equal("IncompleteObservationCoverage", withoutCompleteCoverage.Status);
        Assert.True(withCompleteCoverage.CanCreatePurchaseOrder);
        Assert.Equal("ChronologicalBaselinePassed", withCompleteCoverage.Status);
    }

    [Fact]
    public void CalibrationGate_DoesNotPassWithFewerThanFourEvaluationWindows()
    {
        var result = MerchantForecastCalibrationGate.Evaluate(
            evaluationWindows: 3,
            movingAverageDailyWapePercent: 8m,
            naiveDailyWapePercent: 12m,
            seasonalNaiveDailyWapePercent: 12m,
            hasCompleteDailyObservations: true);

        Assert.False(result.CanCreatePurchaseOrder);
        Assert.Equal("InsufficientEvaluationWindows", result.Status);
    }

    private static ReplenishmentDemandSample[] CreateConstantDemand(int units) =>
        Enumerable.Range(0, 28)
            .Select(offset => new ReplenishmentDemandSample(
                new DateOnly(2026, 11, 1).AddDays(offset), units))
            .ToArray();

    private static ReplenishmentDemandSample[] CreateAlternatingDemand(int peakUnits) =>
        Enumerable.Range(0, 28)
            .Select(offset => new ReplenishmentDemandSample(
                new DateOnly(2026, 11, 1).AddDays(offset),
                offset % 2 == 0 ? 0 : peakUnits))
            .ToArray();
}
