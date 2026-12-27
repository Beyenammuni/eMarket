using eMarket.Application.Common.Constants;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Infrastructure.Services;

public sealed class SellerPlanUsageLimitService(
    IBusinessDbContext dbContext) : ISellerPlanUsageLimitService
{
    public async Task<SellerPlanUsageLimits> GetLimitsAsync(
        Guid businessId,
        CancellationToken cancellationToken = default)
    {
        if (businessId == Guid.Empty)
            return SellerPlanUsageLimits.ForPlanCode("FREE");

        var now = DateTime.UtcNow;
        var scopedBusinessId = BusinessId.Create(businessId);
        var planCode = await (
            from subscription in dbContext.SellerPlanSubscriptions.AsNoTracking()
            join plan in dbContext.SellerPlans.AsNoTracking()
                on subscription.SellerPlanId equals plan.Id
            where subscription.BusinessId == scopedBusinessId &&
                subscription.Status == "Active" &&
                subscription.StartedAt <= now &&
                subscription.ExpiresAt > now &&
                plan.IsActive
            orderby subscription.ExpiresAt descending
            select plan.Code
        ).FirstOrDefaultAsync(cancellationToken);

        return SellerPlanUsageLimits.ForPlanCode(planCode);
    }
}
