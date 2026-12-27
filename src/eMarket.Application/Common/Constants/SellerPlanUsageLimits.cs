namespace eMarket.Application.Common.Constants;

public sealed record SellerPlanUsageLimits(
    int MaxBranches,
    int MaxStaffMembers,
    int MaxProducts)
{
    public static SellerPlanUsageLimits ForPlanCode(string? planCode)
    {
        return planCode?.Trim().ToUpperInvariant() switch
        {
            "PRO_MONTHLY" or "PRO_ANNUAL" => new(10, 25, 5000),
            _ => new(1, 3, 50)
        };
    }
}
