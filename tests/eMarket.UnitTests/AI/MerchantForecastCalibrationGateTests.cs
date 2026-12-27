using eMarket.Application.AI.DecisionEngine;

namespace eMarket.UnitTests.AI;

public sealed class MerchantForecastCalibrationGateTests
{
    [Fact]
    public void Evaluate_AllowsPurchaseOrderOnlyWhenMovingAverageBeatsBothAvailableBaselines()
    {
        var result = MerchantForecastCalibrationGate.Evaluate(
            evaluationWindows: 3,
            movingAverageDailyWapePercent: 18m,
            naiveDailyWapePercent: 22m,
            seasonalNaiveDailyWapePercent: 20m);

        Assert.True(result.CanCreatePurchaseOrder);
        Assert.Equal(true, result.MovingAverageCompetitive);
        Assert.Equal("ChronologicalBaselinePassed", result.Status);
    }

    [Fact]
    public void Evaluate_BlocksWhenNaiveBaselineOutperformsMovingAverage()
    {
        var result = MerchantForecastCalibrationGate.Evaluate(
            evaluationWindows: 3,
            movingAverageDailyWapePercent: 24m,
            naiveDailyWapePercent: 19m,
            seasonalNaiveDailyWapePercent: 21m);

        Assert.False(result.CanCreatePurchaseOrder);
        Assert.False(result.MovingAverageCompetitive);
        Assert.Equal("BaselineOutperformedMovingAverage", result.Status);
    }

    [Fact]
    public void Evaluate_BlocksWhenFewerThanTwoChronologicalWindowsExist()
    {
        var result = MerchantForecastCalibrationGate.Evaluate(
            evaluationWindows: 1,
            movingAverageDailyWapePercent: 10m,
            naiveDailyWapePercent: 20m,
            seasonalNaiveDailyWapePercent: 18m);

        Assert.False(result.CanCreatePurchaseOrder);
        Assert.Equal("InsufficientEvaluationWindows", result.Status);
    }

    [Fact]
    public void Evaluate_BlocksWhenActualsOrBaselineMetricsAreUnavailable()
    {
        var result = MerchantForecastCalibrationGate.Evaluate(
            evaluationWindows: 4,
            movingAverageDailyWapePercent: null,
            naiveDailyWapePercent: null,
            seasonalNaiveDailyWapePercent: null);

        Assert.False(result.CanCreatePurchaseOrder);
        Assert.Null(result.MovingAverageCompetitive);
        Assert.Equal("InsufficientMetricCoverage", result.Status);
    }

    [Fact]
    public void Evaluate_RejectsNegativeWindowCount()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MerchantForecastCalibrationGate.Evaluate(-1, 10m, 20m, 18m));
    }
}
