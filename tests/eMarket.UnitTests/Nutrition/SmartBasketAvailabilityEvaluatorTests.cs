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

    [Fact]
    public void EvaluateBusiness_Should_BeAvailable_WhenOneBranchCanFulfillAllLines()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        var result = SmartBasketAvailabilityEvaluator.EvaluateBusiness(
            [new(first, null, 2), new(second, null, 1)],
            [new(Guid.NewGuid(), [new(first, null, 2), new(second, null, 1)])]);

        result.Status.Should().Be(SmartBasketStockStatus.Available);
        result.EligibleBranchCount.Should().Be(1);
    }

    [Fact]
    public void EvaluateBusiness_Should_NotCombineStockAcrossDifferentBranches()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();

        var result = SmartBasketAvailabilityEvaluator.EvaluateBusiness(
            [new(first, null, 1), new(second, null, 1)],
            [
                new(Guid.NewGuid(), [new(first, null, 5)]),
                new(Guid.NewGuid(), [new(second, null, 5)])
            ]);

        result.Status.Should().Be(SmartBasketStockStatus.Unavailable);
        result.EligibleBranchCount.Should().Be(0);
    }

    [Fact]
    public void EvaluateBusiness_Should_RespectRequiredQuantities()
    {
        var product = Guid.NewGuid();

        var result = SmartBasketAvailabilityEvaluator.EvaluateBusiness(
            [new(product, null, 4)],
            [new(Guid.NewGuid(), [new(product, null, 3)])]);

        result.Status.Should().Be(SmartBasketStockStatus.Unavailable);
    }

    [Fact]
    public void EvaluateBusiness_Should_AggregateDuplicateProductVariantLines()
    {
        var product = Guid.NewGuid();

        var result = SmartBasketAvailabilityEvaluator.EvaluateBusiness(
            [new(product, null, 2), new(product, null, 3)],
            [new(Guid.NewGuid(), [new(product, null, 4)])]);

        result.Status.Should().Be(SmartBasketStockStatus.Unavailable);
    }

    [Fact]
    public void EvaluateBusiness_Should_ReportUnknown_WhenNoBranchHasInventoryRecords()
    {
        var product = Guid.NewGuid();

        var result = SmartBasketAvailabilityEvaluator.EvaluateBusiness(
            [new(product, null, 1)],
            [new(Guid.NewGuid(), [])]);

        result.Status.Should().Be(SmartBasketStockStatus.InventoryNotReported);
    }

    [Fact]
    public void EvaluateBusiness_Should_IgnoreOtherVariants()
    {
        var product = Guid.NewGuid();
        var variant = Guid.NewGuid();

        var result = SmartBasketAvailabilityEvaluator.EvaluateBusiness(
            [new(product, variant, 1)],
            [new(Guid.NewGuid(), [new(product, Guid.NewGuid(), 10)])]);

        result.Status.Should().Be(SmartBasketStockStatus.InventoryNotReported);
    }
}
