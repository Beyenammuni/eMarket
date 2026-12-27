using eMarket.Application.AI.Merchant;
using eMarket.Application.Common.IRepositories;
using FluentAssertions;
using Xunit;

namespace eMarket.UnitTests.AI;

public sealed class MerchantSurplusOpportunityBuilderTests
{
    [Fact]
    public void Build_Should_FlagHighStockCoverAndEstimateUnitsAboveFourteenDayDemand()
    {
        var productId = Guid.NewGuid();
        var result = MerchantSurplusOpportunityBuilder.Build(
        [
            new MerchantProductSignal(productId, "Tomatoes", 100, 30, 45)
        ]);

        result.Should().ContainSingle();
        result[0].ProductId.Should().Be(productId);
        result[0].Estimated14DayDemand.Should().Be(14);
        result[0].EstimatedExcessUnits.Should().Be(86);
        result[0].EstimatedStockCoverDays.Should().Be(100m);
        result[0].Confidence.Should().Be("Moderate");
        result[0].RequiresExpiryReview.Should().BeTrue();
    }

    [Fact]
    public void Build_Should_AbstainFromQuantifyingDormantStockAsSurplus()
    {
        var result = MerchantSurplusOpportunityBuilder.Build(
        [
            new MerchantProductSignal(Guid.NewGuid(), "Apples", 12, 0, 8)
        ]);

        result.Should().ContainSingle();
        result[0].EstimatedExcessUnits.Should().Be(0);
        result[0].Estimated14DayDemand.Should().Be(0);
        result[0].EstimatedStockCoverDays.Should().BeNull();
        result[0].Confidence.Should().Be("Insufficient recent demand history");
        result[0].RecommendedAction.Should().Contain("Do not treat all available stock as excess");
        result[0].Signal.Should().Contain("No sales in the latest 30 days");
        result[0].RequiresExpiryReview.Should().BeTrue();
    }

    [Fact]
    public void Build_Should_NotFlagNormalStockOrProductsWithoutSalesHistory()
    {
        var result = MerchantSurplusOpportunityBuilder.Build(
        [
            new MerchantProductSignal(Guid.NewGuid(), "Bread", 10, 30, 25),
            new MerchantProductSignal(Guid.NewGuid(), "New item", 50, 0, 0),
            new MerchantProductSignal(Guid.NewGuid(), "Unavailable", 0, 20, 15)
        ]);

        result.Should().BeEmpty();
    }

    [Fact]
    public void Build_Should_RejectDuplicateProductSignals()
    {
        var productId = Guid.NewGuid();
        var signal = new MerchantProductSignal(productId, "Apples", 12, 0, 8);

        var act = () => MerchantSurplusOpportunityBuilder.Build([signal, signal]);

        act.Should().Throw<ArgumentException>()
            .WithMessage("*one row per product*");
    }

    [Fact]
    public void Build_Should_RejectMissingProductName()
    {
        var act = () => MerchantSurplusOpportunityBuilder.Build(
        [
            new MerchantProductSignal(Guid.NewGuid(), "", 12, 4, 8)
        ]);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Build_Should_RejectInvalidInventorySignals()
    {
        var act = () => MerchantSurplusOpportunityBuilder.Build(
        [
            new MerchantProductSignal(Guid.NewGuid(), "Invalid", -1, 4, 3)
        ]);

        act.Should().Throw<ArgumentException>();
    }
}
