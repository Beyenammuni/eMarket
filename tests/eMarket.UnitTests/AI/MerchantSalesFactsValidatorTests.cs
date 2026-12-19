using eMarket.Application.AI.Merchant;
using eMarket.Application.Common.IRepositories;
using FluentAssertions;
using Xunit;

namespace eMarket.UnitTests.AI;

public sealed class MerchantSalesFactsValidatorTests
{
    [Fact]
    public void Validate_Should_Accept_Reconciled_Sales_Aggregates()
    {
        var summary = new MerchantSalesSummary(2, 5, 125m, 5m, 0);
        var dailySales = new[]
        {
            new MerchantDailySales(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), 1, 2, 50m),
            new MerchantDailySales(new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc), 1, 3, 75m)
        };
        var topProducts = new[]
        {
            new MerchantTopProduct(Guid.NewGuid(), "Milk", 3, 75m),
            new MerchantTopProduct(Guid.NewGuid(), "Bread", 2, 50m)
        };

        var act = () => MerchantSalesFactsValidator.Validate(
            summary, dailySales, topProducts);

        act.Should().NotThrow();
    }

    [Fact]
    public void Validate_Should_Reject_Mismatched_Daily_And_Summary_Totals()
    {
        var summary = new MerchantSalesSummary(2, 5, 125m, 5m, 0);
        var dailySales = new[]
        {
            new MerchantDailySales(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), 1, 2, 50m),
            new MerchantDailySales(new DateTime(2026, 12, 2, 0, 0, 0, DateTimeKind.Utc), 1, 2, 75m)
        };

        var act = () => MerchantSalesFactsValidator.Validate(
            summary, dailySales, Array.Empty<MerchantTopProduct>());

        act.Should().Throw<MerchantAnalyticsDataException>();
    }

    [Fact]
    public void Validate_Should_Reject_Top_Product_Units_Above_Total_Units()
    {
        var summary = new MerchantSalesSummary(1, 4, 100m, 0m, 0);
        var dailySales = new[]
        {
            new MerchantDailySales(new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc), 1, 4, 100m)
        };
        var topProducts = new[]
        {
            new MerchantTopProduct(Guid.NewGuid(), "Milk", 5, 100m)
        };

        var act = () => MerchantSalesFactsValidator.Validate(
            summary, dailySales, topProducts);

        act.Should().Throw<MerchantAnalyticsDataException>();
    }
}
