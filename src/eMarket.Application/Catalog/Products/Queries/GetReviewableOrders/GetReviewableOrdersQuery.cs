using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Queries.GetReviewableOrders;

public sealed record GetReviewableOrdersQuery(Guid ProductId)
    : IRequest<Result<IReadOnlyCollection<ReviewableOrderResponse>>>;

public sealed record ReviewableOrderResponse(
    Guid OrderId,
    DateTime OrderDate,
    bool AlreadyReviewed);
