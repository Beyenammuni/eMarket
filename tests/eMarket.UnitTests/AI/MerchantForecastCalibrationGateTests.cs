using eMarket.Application.AI.DecisionEngine;

namespace eMarket.UnitTests.AI;

public sealed class MerchantForecastCalibrationGateTests
{
    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(0, 0, 10)]
    [InlineData(0, 10, 0)]
    public void Evaluate_PerfectBaselineCannotBeBeaten(int model, int naive, int seasonal)
    {
        var result = MerchantForecastCalibrationGate.Evaluate(4, model, naive, seasonal, true);

        Assert.False(result.CanCreatePurchaseOrder);
        Assert.Equal("InsufficientImprovementMargin", result.Status);
    }

    [Fact]
    public void Evaluate_AllowsExactlyFivePercentImprovementOverPositiveBaseline()
    {
        var result = MerchantForecastCalibrationGate.Evaluate(4, 19m, 20m, 21m, true);

        Assert.True(result.CanCreatePurchaseOrder);
    }

    [Fact]
    public void Evaluate_AllowsPurchaseOrderOnlyWhenMovingAverageBeatsBothAvailableBaselines()
    {
        var result = MerchantForecastCalibrationGate.Evaluate(
            evaluationWindows: 4,
            movingAverageDailyWapePercent: 15m,
            naiveDailyWapePercent: 22m,
            seasonalNaiveDailyWapePercent: 20m,
            hasCompleteDailyObservations: true);

        Assert.True(result.CanCreatePurchaseOrder);
        Assert.Equal(true, result.MovingAverageCompetitive);
        Assert.Equal("ChronologicalBaselinePassed", result.Status);
    }

    [Fact]
    public void Evaluate_BlocksWhenNaiveBaselineOutperformsMovingAverage()
    {
        var result = MerchantForecastCalibrationGate.Evaluate(
            evaluationWindows: 4,
            movingAverageDailyWapePercent: 24m,
            naiveDailyWapePercent: 19m,
            seasonalNaiveDailyWapePercent: 21m,
            hasCompleteDailyObservations: true);

        Assert.False(result.CanCreatePurchaseOrder);
        Assert.False(result.MovingAverageCompetitive);
        Assert.Equal("BaselineOutperformedMovingAverage", result.Status);
    }

    [Fact]
    public void Evaluate_BlocksWhenFewerThanFourChronologicalWindowsExist()
    {
        var result = MerchantForecastCalibrationGate.Evaluate(
            evaluationWindows: 3,
            movingAverageDailyWapePercent: 10m,
            naiveDailyWapePercent: 20m,
            seasonalNaiveDailyWapePercent: 18m,
            hasCompleteDailyObservations: true);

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
            seasonalNaiveDailyWapePercent: null,
            hasCompleteDailyObservations: true);

        Assert.False(result.CanCreatePurchaseOrder);
        Assert.Null(result.MovingAverageCompetitive);
        Assert.Equal("InsufficientMetricCoverage", result.Status);
    }

    [Fact]
    public void Evaluate_BlocksMarginalWapeImprovement()
    {
        var result = MerchantForecastCalibrationGate.Evaluate(
            evaluationWindows: 6,
            movingAverageDailyWapePercent: 19.5m,
            naiveDailyWapePercent: 20m,
            seasonalNaiveDailyWapePercent: 22m,
            hasCompleteDailyObservations: true);
        Assert.False(result.CanCreatePurchaseOrder);
        Assert.Equal("InsufficientImprovementMargin", result.Status);
    }

    [Fact]
    public void Evaluate_BlocksWhenDailyObservationCoverageIsNotProven()
    {
        var result = MerchantForecastCalibrationGate.Evaluate(
            evaluationWindows: 20,
            movingAverageDailyWapePercent: 10m,
            naiveDailyWapePercent: 20m,
            seasonalNaiveDailyWapePercent: 21m,
            hasCompleteDailyObservations: false);
        Assert.False(result.CanCreatePurchaseOrder);
        Assert.Equal("IncompleteObservationCoverage", result.Status);
    }

    [Fact]
    public void Evaluate_RejectsNegativeWindowCount()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            MerchantForecastCalibrationGate.Evaluate(-1, 10m, 20m, 18m));
    }
}
