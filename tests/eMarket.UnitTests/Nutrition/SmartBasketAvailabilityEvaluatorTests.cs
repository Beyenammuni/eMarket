using eMarket.Application.Common.IRepositories;
using eMarket.Application.Nutrition.Basket.Queries.GetSmartBasket;
using FluentAssertions;

namespace eMarket.UnitTests.Nutrition;

public sealed class SmartBasketAvailabilityEvaluatorTests
{
    [Fact]
    public void Evaluate_Should_ReturnAvailable_WhenMatchingVariantHasSellableStock()
    {
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        ProductStockAvailability[] inventory =
        [
            new(productId, variantId, 4)
        ];

        var result = SmartBasketAvailabilityEvaluator.Evaluate(
            productId,
            variantId,
            inventory);

        result.Should().Be(SmartBasketStockStatus.Available);
    }

    [Fact]
    public void Evaluate_Should_ReturnUnavailable_WhenMatchingVariantHasZeroSellableStock()
    {
        var productId = Guid.NewGuid();
        var variantId = Guid.NewGuid();
        ProductStockAvailability[] inventory =
        [
            new(productId, variantId, 0)
        ];

        var result = SmartBasketAvailabilityEvaluator.Evaluate(
            productId,
            variantId,
            inventory);

        result.Should().Be(SmartBasketStockStatus.Unavailable);
    }

    [Fact]
    public void Evaluate_Should_NotUseStockFromAnotherVariant()
    {
        var productId = Guid.NewGuid();
        var selectedVariantId = Guid.NewGuid();
        ProductStockAvailability[] inventory =
        [
            new(productId, Guid.NewGuid(), 8)
        ];

        var result = SmartBasketAvailabilityEvaluator.Evaluate(
            productId,
            selectedVariantId,
            inventory);

        result.Should().Be(SmartBasketStockStatus.InventoryNotReported);
    }

    [Fact]
    public void Evaluate_Should_DistinguishMissingInventoryFromZeroStock()
    {
        var result = SmartBasketAvailabilityEvaluator.Evaluate(
            Guid.NewGuid(),
            null,
            []);

        result.Should().Be(SmartBasketStockStatus.InventoryNotReported);
    }
}
