using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Businesses.Queries.GetSellerPlanSubscriptionHistory;

public sealed class GetSellerPlanSubscriptionHistoryQueryHandler(
    IBusinessDbContext dbContext)
    : IRequestHandler<GetSellerPlanSubscriptionHistoryQuery, IReadOnlyList<SellerPlanSubscriptionHistoryDto>>
{
    public async Task<IReadOnlyList<SellerPlanSubscriptionHistoryDto>> Handle(
        GetSellerPlanSubscriptionHistoryQuery request,
        CancellationToken cancellationToken)
    {
        if (request.BusinessId == Guid.Empty)
            return [];

        var businessId = BusinessId.Create(request.BusinessId);
        var now = DateTime.UtcNow;

        return await (
            from subscription in dbContext.SellerPlanSubscriptions.AsNoTracking()
            join plan in dbContext.SellerPlans.AsNoTracking()
                on subscription.SellerPlanId equals plan.Id
            where subscription.BusinessId == businessId
            orderby subscription.CreatedAt descending
            select new SellerPlanSubscriptionHistoryDto(
                subscription.Id,
                plan.Id,
                plan.Code,
                plan.Name,
                plan.Price,
                plan.Currency,
                subscription.Status,
                subscription.StartedAt,
                subscription.ExpiresAt,
                subscription.CreatedAt,
                subscription.Status == "Active" &&
                    subscription.StartedAt <= now &&
                    subscription.ExpiresAt > now))
            .ToListAsync(cancellationToken);
    }
}
