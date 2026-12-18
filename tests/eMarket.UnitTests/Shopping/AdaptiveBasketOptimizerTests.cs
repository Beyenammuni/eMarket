using eMarket.Application.AI.Shopping.Models;
using eMarket.Application.Shopping.AdaptiveBasket;
using eMarket.Domain.Common;
using FluentAssertions;

namespace eMarket.UnitTests.Shopping;

public sealed class AdaptiveBasketOptimizerTests
{
    private readonly AdaptiveBasketOptimizer _optimizer = new();

    [Fact]
    public void Optimize_ShouldReturnThreePlansWithinBudgetAndStock()
    {
        var products = new[]
        {
            Item("Rice", 12m, 10, 1, 1, 1),
            Item("Milk", 8m, 3, 1, 2, 2),
            Item("Soap", 5m, 8, 2, 3, 3),
            Item("Bread", 4m, 4, 2, 1, 4)
        };

        var plans = _optimizer.Optimize(products, 30m);

        plans.Should().HaveCount(3);
        foreach (var plan in plans)
        {
            plan.Total.Should().BeLessThanOrEqualTo(30m);
            plan.RemainingBudget.Should().Be(30m - plan.Total);
            plan.Items.Should().OnlyContain(x =>
                x.Quantity > 0 && x.Quantity <= x.AvailableStock);
        }
    }

    [Fact]
    public void Optimize_ShouldNotSelectProductsThatExceedBudgetOrHaveNoStock()
    {
        var products = new[]
        {
            Item("Expensive", 100m, 10, 1, 1, 1),
            Item("Unavailable", 1m, 0, 1, 2, 2)
        };

        var plans = _optimizer.Optimize(products, 10m);

        plans.SelectMany(x => x.Items).Should().BeEmpty();
    }

    [Fact]
    public void Optimize_ShouldBeDeterministicRegardlessOfCandidateOrder()
    {
        var products = new[]
        {
            Item("Rice", 12m, 10, 1, 1, 1),
            Item("Milk", 8m, 3, 1, 2, 2),
            Item("Soap", 5m, 8, 2, 3, 3),
            Item("Bread", 4m, 4, 2, 1, 4),
            Item("Oats", 5m, 8, 2, 3, 5)
        };

        var forward = _optimizer.Optimize(products, 30m);
        var reverse = _optimizer.Optimize(products.Reverse().ToArray(), 30m);

        forward.Should().BeEquivalentTo(reverse, options => options.WithStrictOrdering());
    }

    [Fact]
    public void Optimize_ShouldChooseCheapestRecordForDuplicateProductId()
    {
        var productId = GuidFrom(10);
        var expensive = new ShoppingProductItem(
            productId, "Same", "Same", "SKU-2", 9m, Currency.TRY,
            null, 5, GuidFrom(2), GuidFrom(1));
        var cheaper = new ShoppingProductItem(
            productId, "Same", "Same", "SKU-1", 4m, Currency.TRY,
            null, 5, GuidFrom(2), GuidFrom(1));

        var plans = _optimizer.Optimize([expensive, cheaper], 10m);

        plans[0].Items.Should().ContainSingle()
            .Which.UnitPrice.Should().Be(4m);
    }

    [Fact]
    public void Optimize_ShouldCapAffordableQuantityAtStockWithoutIntegerOverflow()
    {
        var tinyPrice = Item("Tiny", 0.0000001m, 2, 1, 1, 1);

        var plans = _optimizer.Optimize([tinyPrice], 1_000_000m);

        plans.Should().OnlyContain(plan =>
            plan.Items.Single().Quantity == 2 &&
            plan.Total == 0.00m);
    }

    private static ShoppingProductItem Item(
        string name, decimal price, int stock, int business, int category, int product) =>
        new(GuidFrom(product), name, name, name, price, Currency.TRY, null,
            stock, GuidFrom(business), GuidFrom(category));

    private static Guid GuidFrom(int value) =>
        Guid.Parse($"00000000-0000-0000-0000-{value:000000000000}");
}
