using eMarket.Domain.Payments;

namespace eMarket.UnitTests.Payments;

public class CommissionRefundCalculationTests
{
    [Fact]
    public void FullRefundAcrossMultiplePartialRequests_ReversesExactOriginalCommission()
    {
        var first = CommissionRefundCalculation.Calculate(99.99m, 10m, 0m, 0m, 33.33m);
        var second = CommissionRefundCalculation.Calculate(99.99m, 10m, 33.33m, first, 33.33m);
        var third = CommissionRefundCalculation.Calculate(99.99m, 10m, 66.66m, first + second, 33.33m);
        Assert.Equal(3.33m, first);
        Assert.Equal(3.34m, second);
        Assert.Equal(3.33m, third);
        Assert.Equal(10m, first + second + third);
    }

    [Fact]
    public void MultiplePartialRefunds_CannotExceedOriginalEligibleAmount()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CommissionRefundCalculation.Calculate(100m, 10m, 90m, 9m, 10.01m));
    }

    [Fact]
    public void InconsistentHistoricalReversal_RequiresReconciliation()
    {
        Assert.Throws<InvalidOperationException>(() =>
            CommissionRefundCalculation.Calculate(100m, 10m, 50m, 4m, 10m));
    }

    [Fact]
    public void MidpointUsesAwayFromZero()
    {
        Assert.Equal(0.01m, CommissionRefundCalculation.Calculate(2m, 0.01m, 0m, 0m, 1m));
    }
}
