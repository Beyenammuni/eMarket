using eMarket.Application.AI.Merchant;

namespace eMarket.UnitTests.AI;

public sealed class MerchantInventoryStockProjectionTests
{
    [Fact]
    public void Calculate_UsesOnlyEligibleLotStock()
    {
        var result = MerchantInventoryStockProjection.Calculate(
            aggregateAvailableStock: 25,
            eligibleLotAvailableStock: 14);

        Assert.Equal(14, result.AvailableStock);
        Assert.Equal(11, result.ExcludedUntrackedStockUnits);
        Assert.Equal(0, result.LotInventoryMismatchUnits);
    }

    [Fact]
    public void Calculate_ReportsLotStockThatExceedsAggregateControlTotal()
    {
        var result = MerchantInventoryStockProjection.Calculate(
            aggregateAvailableStock: 8,
            eligibleLotAvailableStock: 12);

        Assert.Equal(8, result.AvailableStock);
        Assert.Equal(0, result.ExcludedUntrackedStockUnits);
        Assert.Equal(4, result.LotInventoryMismatchUnits);
    }

    [Fact]
    public void Calculate_DoesNotReportNegativeStock()
    {
        var result = MerchantInventoryStockProjection.Calculate(
            aggregateAvailableStock: -3,
            eligibleLotAvailableStock: -2);

        Assert.Equal(0, result.AvailableStock);
        Assert.Equal(0, result.ExcludedUntrackedStockUnits);
        Assert.Equal(0, result.LotInventoryMismatchUnits);
    }
}
