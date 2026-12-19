using MediatR;

namespace eMarket.Application.Businesses.Queries.GetSellerPlanSubscriptionHistory;

public sealed record GetSellerPlanSubscriptionHistoryQuery(Guid BusinessId)
    : IRequest<IReadOnlyList<SellerPlanSubscriptionHistoryDto>>;

public sealed record SellerPlanSubscriptionHistoryDto(
    Guid SubscriptionId,
    Guid SellerPlanId,
    string PlanCode,
    string PlanName,
    decimal PlanPrice,
    string Currency,
    string Status,
    DateTime StartedAt,
    DateTime ExpiresAt,
    DateTime CreatedAt,
    bool IsCurrentlyActive);
