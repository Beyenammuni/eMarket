using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Queries.GetProductReviews;

public sealed record GetProductReviewsQuery(
    Guid ProductId,
    int Page = 1,
    int PageSize = 10) : IRequest<Result<GetProductReviewsResponse>>;

public sealed record GetProductReviewsResponse(
    Guid ProductId,
    int Page,
    int PageSize,
    int TotalCount,
    decimal AverageRating,
    int RatingCount,
    IReadOnlyCollection<ProductReviewItemResponse> Items);

public sealed record ProductReviewItemResponse(
    Guid Id,
    int Rating,
    string? Title,
    string Comment,
    DateTime CreatedAt,
    bool VerifiedPurchase);
