using eMarket.Application.AI.Merchant;
using eMarket.Application.Common.IRepositories;
using FluentAssertions;

namespace eMarket.UnitTests.AI;

public sealed class MerchantProductDemandForecasterTests
{
    [Fact]
    public void BuildProducts_Should_ForecastEachProductIndependently_OnlyWithExplicitZeroDays()
    {
        var toUtc = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc);
        var fromUtc = toUtc.AddDays(-8);
        var milkId = Guid.NewGuid();
        var breadId = Guid.NewGuid();
        var facts = new[]
        {
            new MerchantProductDailySales(milkId, "Milk", toUtc.AddDays(-7), 4),
            new MerchantProductDailySales(milkId, "Milk", toUtc.AddDays(-5), 10),
            new MerchantProductDailySales(breadId, "Bread", toUtc.AddDays(-1), 7)
        };

        Assert.Empty(MerchantDemandForecaster.BuildProducts(facts,fromUtc,toUtc));
        facts = facts.Concat(new[] { milkId,breadId }.SelectMany(id => Enumerable.Range(1,7)
            .Where(i => !facts.Any(row => row.ProductId == id && row.Date == toUtc.AddDays(-i)))
            .Select(i => new MerchantProductDailySales(id,id == milkId ? "Milk" : "Bread",toUtc.AddDays(-i),0)))).ToArray();
        var result = MerchantDemandForecaster.BuildProducts(facts, fromUtc, toUtc);

        result.Should().HaveCount(2);
        result.Should().ContainSingle(x => x.ProductId == milkId)
            .Which.EstimatedUnits.Should().Be(14m);
        result.Should().ContainSingle(x => x.ProductId == breadId)
            .Which.EstimatedUnits.Should().Be(7m);
        result.Single(x => x.ProductId == milkId).SampleDays.Should().Be(7);
        result.Single(x => x.ProductId == milkId).HistoricalDaysWithSales.Should().Be(2);
        result.Single(x => x.ProductId == milkId).AccuracyMeasured.Should().BeFalse();
        result.Single(x => x.ProductId == milkId).ForecastWindowEndUtc.Should().Be(toUtc.AddDays(7));
    }

    [Fact]
    public void BuildProducts_Should_RespectShortReportingPeriod_AndIgnoreEarlierRows()
    {
        var fromUtc = new DateTime(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc);
        var toUtc = new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
        var productId = Guid.NewGuid();
        var facts = new[]
        {
            new MerchantProductDailySales(productId, "Rice", fromUtc.AddDays(-1), 100),
            new MerchantProductDailySales(productId, "Rice", fromUtc, 2),
            new MerchantProductDailySales(productId, "Rice", fromUtc.AddDays(1), 0),
            new MerchantProductDailySales(productId, "Rice", fromUtc.AddDays(2), 0),
            new MerchantProductDailySales(productId, "Rice", toUtc.AddDays(-1), 6)
        };

        var result = MerchantDemandForecaster.BuildProducts(facts, fromUtc, toUtc);

        result.Should().ContainSingle();
        result[0].SampleDays.Should().Be(4);
        result[0].HistoricalDaysWithSales.Should().Be(2);
        result[0].EstimatedUnits.Should().Be(14m);
    }

    [Fact]
    public void BuildProducts_Should_RejectNegativeProductUnits()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var toUtc = fromUtc.AddDays(8);
        var facts = new[]
        {
            new MerchantProductDailySales(Guid.NewGuid(), "Coffee", fromUtc, -1)
        };

        var act = () => MerchantDemandForecaster.BuildProducts(facts, fromUtc, toUtc);

        act.Should().Throw<MerchantAnalyticsDataException>();
    }

    [Fact]
    public void BuildProducts_Should_RejectInvalidUtcPeriod()
    {
        var fromUtc = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Unspecified);
        var toUtc = new DateTime(2026, 12, 9, 0, 0, 0, DateTimeKind.Utc);

        var act = () => MerchantDemandForecaster.BuildProducts(
            Array.Empty<MerchantProductDailySales>(), fromUtc, toUtc);

        act.Should().Throw<ArgumentException>();
    }
}
