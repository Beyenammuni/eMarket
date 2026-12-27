using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Queries.GetProductReviews;

internal sealed class GetProductReviewsQueryHandler
    : IRequestHandler<GetProductReviewsQuery, Result<GetProductReviewsResponse>>
{
    private readonly IProductRepository _productRepository;
    private readonly IProductReviewRepository _reviewRepository;

    public GetProductReviewsQueryHandler(
        IProductRepository productRepository,
        IProductReviewRepository reviewRepository)
    {
        _productRepository = productRepository;
        _reviewRepository = reviewRepository;
    }

    public async Task<Result<GetProductReviewsResponse>> Handle(
        GetProductReviewsQuery request,
        CancellationToken cancellationToken)
    {
        if (request.Page < 1 || request.PageSize is < 1 or > 50)
            return Result<GetProductReviewsResponse>.Failure(new Error(
                "ProductReview.InvalidPaging",
                "Page must be positive and page size must be between 1 and 50."));

        var productId = ProductId.Create(request.ProductId);
        var product = await _productRepository.GetByIdAsync(productId, cancellationToken);
        if (product is null || product.IsDeleted)
            return Result<GetProductReviewsResponse>.Failure(ProductErrors.NotFound);

        var result = await _reviewRepository.GetPagedByProductAsync(
            productId,
            request.Page,
            request.PageSize,
            cancellationToken);

        var items = result.Items.Select(review => new ProductReviewItemResponse(
            review.Id,
            review.Rating,
            review.Title,
            review.Comment,
            review.CreatedAt,
            true)).ToList();

        return Result<GetProductReviewsResponse>.Success(new GetProductReviewsResponse(
            productId.Value,
            request.Page,
            request.PageSize,
            result.TotalCount,
            result.AverageRating,
            result.TotalCount,
            items));
    }
}