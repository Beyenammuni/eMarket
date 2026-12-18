using eMarket.Domain.Procurement;

namespace eMarket.UnitTests.Procurement;

public sealed class B2BCommissionPolicyTests
{
    private static readonly DateTime Now = new(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(0)]
    [InlineData(2.5)]
    [InlineData(100)]
    public void Create_AcceptsValidCommissionRates(double rate)
    {
        var policy = B2BCommissionPolicy.Create((decimal)rate, Guid.NewGuid(), Now);

        Assert.Equal((decimal)rate, policy.Rate);
        Assert.True(policy.IsActive);
        Assert.Equal(Now, policy.EffectiveFromUtc);
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(100.01)]
    public void Create_RejectsRatesOutsideRange(double rate)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            B2BCommissionPolicy.Create((decimal)rate, Guid.NewGuid(), Now));
    }

    [Fact]
    public void Deactivate_EndsCurrentPolicy()
    {
        var policy = B2BCommissionPolicy.Create(2m, Guid.NewGuid(), Now);

        policy.Deactivate(Now.AddDays(1));

        Assert.False(policy.IsActive);
    }
}
