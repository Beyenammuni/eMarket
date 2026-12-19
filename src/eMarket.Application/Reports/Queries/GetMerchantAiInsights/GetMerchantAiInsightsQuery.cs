using eMarket.Application.AI.Merchant;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Reports.Queries.GetMerchantAiInsights;

public sealed record GetMerchantAiInsightsQuery(
    Guid? BranchId,
    DateTime? FromUtc,
    DateTime? ToUtc,
    Guid? BusinessId = null)
    : IRequest<Result<MerchantAiInsights>>;
