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
            Item("Rice", 12m, 10, 1, 1),
            Item("Milk", 8m, 3, 1, 2),
            Item("Soap", 5m, 8, 2, 3),
            Item("Bread", 4m, 4, 2, 1)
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
            Item("Expensive", 100m, 10, 1, 1),
            Item("Unavailable", 1m, 0, 1, 2)
        };

        var plans = _optimizer.Optimize(products, 10m);

        plans.Should().OnlyContain(x => x.Items.Should().BeEmpty());
    }

    private static ShoppingProductItem Item(
        string name, decimal price, int stock, int business, int category) =>
        new(Guid.NewGuid(), name, name, name, price, Currency.TRY, null,
            stock, GuidFrom(business), GuidFrom(category));

    private static Guid GuidFrom(int value) =>
        Guid.Parse($"00000000-0000-0000-0000-{value:000000000000}");
}
