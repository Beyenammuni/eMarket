using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;

namespace eMarket.UnitTests.Procurement;

public sealed class ProducerSupplyOfferBranchCoverageTests
{
    private static readonly DateTime Now =
        new(2026, 12, 27, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Create_RequiresOfferBranchAndUtcTimestamp()
    {
        var coverage = ProducerSupplyOfferBranchCoverage.Create(
            Guid.NewGuid(), BranchId.New(), Now);

        Assert.True(coverage.IsActive);
        Assert.Equal(Now, coverage.CreatedAtUtc);
        Assert.Equal(Now, coverage.UpdatedAtUtc);
    }

    [Fact]
    public void SetServiceable_CanDisableAndReactivateCoverage()
    {
        var coverage = ProducerSupplyOfferBranchCoverage.Create(
            Guid.NewGuid(), BranchId.New(), Now);

        coverage.SetServiceable(false, Now.AddMinutes(1));
        Assert.False(coverage.IsActive);
        Assert.Equal(Now.AddMinutes(1), coverage.UpdatedAtUtc);

        coverage.SetServiceable(true, Now.AddMinutes(2));
        Assert.True(coverage.IsActive);
        Assert.Equal(Now.AddMinutes(2), coverage.UpdatedAtUtc);
    }
}
