using eMarket.Application.AI.Merchant;
using eMarket.Application.Common.IRepositories;
using FluentAssertions;
using Xunit;

namespace eMarket.UnitTests.AI;

public sealed class MerchantDemandForecasterTests
{
    [Fact]
    public void Build_Should_UseSevenCalendarDaysAndMarkAccuracyUnmeasured()
    {
        var toUtc = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc);
        var dailySales = new[]
        {
            new MerchantDailySales(toUtc.AddDays(-7), 1, 2, 10m),
            new MerchantDailySales(toUtc.AddDays(-5), 1, 4, 20m),
            new MerchantDailySales(toUtc.AddDays(-1), 1, 1, 5m)
        };

        var sparse = MerchantDemandForecaster.Build(dailySales,toUtc.AddDays(-30),toUtc);
        Assert.Null(sparse.EstimatedUnits);
        dailySales = dailySales.Concat(new[] { -6,-4,-3,-2 }.Select(offset =>
            new MerchantDailySales(toUtc.AddDays(offset),0,0,0m))).ToArray();
        var forecast = MerchantDemandForecaster.Build(
            dailySales,
            toUtc.AddDays(-30),
            toUtc);

        forecast.EstimatedUnits.Should().Be(7m);
        forecast.HistoricalDaysWithSales.Should().Be(3);
        forecast.DataCoverage.Should().Be("3/7 gün satış kaydı");
        forecast.SampleDays.Should().Be(7);
        forecast.AccuracyMeasured.Should().BeFalse();
        forecast.ForecastWindowEndUtc.Should().Be(toUtc.AddDays(7));
    }

    [Fact]
    public void Build_Should_NotTreatDaysBeforeRequestedPeriodAsZeroSales()
    {
        var toUtc = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc);
        var fromUtc = toUtc.AddDays(-2);
        var dailySales = new[]
        {
            new MerchantDailySales(toUtc.AddDays(-2), 1, 2, 10m),
            new MerchantDailySales(toUtc.AddDays(-1), 1, 4, 20m)
        };

        var forecast = MerchantDemandForecaster.Build(
            dailySales,
            fromUtc,
            toUtc);

        forecast.EstimatedUnits.Should().Be(21m);
        forecast.HistoricalDaysWithSales.Should().Be(2);
        forecast.SampleDays.Should().Be(2);
        forecast.DataCoverage.Should().Be("2/2 gün satış kaydı");
    }

    [Fact]
    public void OperationalInsights_Should_Expose_All_Active_Products_In_InventoryFacts()
    {
        var signals = new[]
        {
            new MerchantProductSignal(Guid.NewGuid(), "Tomato", 12, 0, 9),
            new MerchantProductSignal(Guid.NewGuid(), "Milk", 0, 5, 3),
            new MerchantProductSignal(Guid.NewGuid(), "Bread", 25, 10, 8)
        };

        var result = MerchantOperationalInsightsBuilder.Build(signals, null);

        result.InventoryProducts.Should().HaveCount(3);
        result.InventoryProducts.Should().Contain(x =>
            x.ProductName == "Tomato" && x.AvailableUnits == 12);
        result.InventoryProducts.Should().Contain(x =>
            x.ProductName == "Milk" && x.AvailableUnits == 0);
        result.InventoryProducts.Should().Contain(x =>
            x.ProductName == "Bread" && x.AvailableUnits == 25);
    }

    [Fact]
    public void OperationalInsights_Should_SeparateZeroStockSlowMoversAndReorderEstimate()
    {
        var signals = new[]
        {
            new MerchantProductSignal(Guid.NewGuid(), "Out", 0, 10, 4),
            new MerchantProductSignal(Guid.NewGuid(), "Dormant", 3, 0, 8),
            new MerchantProductSignal(Guid.NewGuid(), "Stable", 20, 30, 30)
        };
        var result = MerchantOperationalInsightsBuilder.Build(signals, null);
        result.StockAlerts.Should().ContainSingle().Which.ProductName.Should().Be("Out");
        result.SlowMovingProducts.Should().ContainSingle().Which.ProductName.Should().Be("Dormant");
        result.ReorderSuggestions.Should().Contain(x => x.ProductName == "Out" && x.SuggestedUnits == 5);
        result.ReorderSuggestions.Should().NotContain(x => x.ProductName == "Dormant");
        result.ForecastAccuracyMeasured.Should().BeFalse();
    }
}
