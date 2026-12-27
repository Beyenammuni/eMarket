using eMarket.Application.Common.Constants;

namespace eMarket.Application.Common.Interfaces;

public interface ISellerPlanUsageLimitService
{
    Task<SellerPlanUsageLimits> GetLimitsAsync(
        Guid businessId,
        CancellationToken cancellationToken = default);
}
