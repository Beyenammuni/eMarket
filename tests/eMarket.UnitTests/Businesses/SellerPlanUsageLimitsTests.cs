using eMarket.Application.Common.Constants;

namespace eMarket.UnitTests.Businesses;

public sealed class SellerPlanUsageLimitsTests
{
    [Fact]
    public void FreePlan_HasExplicitStarterCaps()
    {
        var limits = SellerPlanUsageLimits.ForPlanCode("FREE");

        Assert.Equal(1, limits.MaxBranches);
        Assert.Equal(3, limits.MaxStaffMembers);
        Assert.Equal(50, limits.MaxProducts);
    }

    [Theory]
    [InlineData("PRO_MONTHLY")]
    [InlineData("PRO_ANNUAL")]
    public void ProPlans_ShareGrowthCaps(string planCode)
    {
        var limits = SellerPlanUsageLimits.ForPlanCode(planCode);

        Assert.Equal(10, limits.MaxBranches);
        Assert.Equal(25, limits.MaxStaffMembers);
        Assert.Equal(5000, limits.MaxProducts);
    }

    [Fact]
    public void UnknownOrMissingPlan_FailsClosedToFreeCaps()
    {
        Assert.Equal(
            SellerPlanUsageLimits.ForPlanCode("FREE"),
            SellerPlanUsageLimits.ForPlanCode(null));
        Assert.Equal(
            SellerPlanUsageLimits.ForPlanCode("FREE"),
            SellerPlanUsageLimits.ForPlanCode("UNRECOGNIZED"));
    }
}
