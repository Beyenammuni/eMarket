using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Sales.Orders;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Queries.GetReviewableOrders;

internal sealed class GetReviewableOrdersQueryHandler
    : IRequestHandler<GetReviewableOrdersQuery, Result<IReadOnlyCollection<ReviewableOrderResponse>>>
{
    private readonly ICurrentUser _currentUser;
    private readonly IOrderRepository _orderRepository;
    private readonly IProductRepository _productRepository;
    private readonly IProductReviewRepository _reviewRepository;

    public GetReviewableOrdersQueryHandler(
        ICurrentUser currentUser,
        IOrderRepository orderRepository,
        IProductRepository productRepository,
        IProductReviewRepository reviewRepository)
    {
        _currentUser = currentUser;
        _orderRepository = orderRepository;
        _productRepository = productRepository;
        _reviewRepository = reviewRepository;
    }

    public async Task<Result<IReadOnlyCollection<ReviewableOrderResponse>>> Handle(
        GetReviewableOrdersQuery request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (userId is null)
            return Result<IReadOnlyCollection<ReviewableOrderResponse>>.Failure(new Error(
                "ProductReview.AuthenticationRequired",
                "Sign in to see orders eligible for review."));

        var productId = ProductId.Create(request.ProductId);
        var product = await _productRepository.GetByIdAsync(productId, cancellationToken);
        if (product is null || product.IsDeleted)
            return Result<IReadOnlyCollection<ReviewableOrderResponse>>.Failure(ProductErrors.NotFound);

        var orders = await _orderRepository.GetByUserIdAsync(userId, cancellationToken);
        var eligible = new List<ReviewableOrderResponse>();

        foreach (var order in orders.Where(x =>
            x.Status == OrderStatus.Delivered &&
            x.Items.Any(item => item.ProductId == productId)))
        {
            var alreadyReviewed = await _reviewRepository.ExistsAsync(
                productId,
                userId,
                order.Id,
                cancellationToken);

            eligible.Add(new ReviewableOrderResponse(
                order.Id.Value,
                order.CreatedAt,
                alreadyReviewed));
        }

        return Result<IReadOnlyCollection<ReviewableOrderResponse>>.Success(
            eligible.OrderByDescending(x => x.OrderDate).ToList());
    }
}