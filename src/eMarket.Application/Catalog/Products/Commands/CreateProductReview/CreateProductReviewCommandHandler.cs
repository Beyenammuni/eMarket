using eMarket.Application.Common.IRepositories;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Sales.Orders;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Products.Commands.CreateProductReview;

internal sealed class CreateProductReviewCommandHandler
    : IRequestHandler<CreateProductReviewCommand, Result<Guid>>
{
    private readonly IProductReviewRepository _reviewRepository;
    private readonly IOrderRepository _orderRepository;
    private readonly IProductRepository _productRepository;
    private readonly ICurrentUser _currentUser;
    private readonly IUnitOfWork _unitOfWork;

    public CreateProductReviewCommandHandler(
        IProductReviewRepository reviewRepository,
        IOrderRepository orderRepository,
        IProductRepository productRepository,
        ICurrentUser currentUser,
        IUnitOfWork unitOfWork)
    {
        _reviewRepository = reviewRepository;
        _orderRepository = orderRepository;
        _productRepository = productRepository;
        _currentUser = currentUser;
        _unitOfWork = unitOfWork;
    }

    public async Task<Result<Guid>> Handle(
        CreateProductReviewCommand request,
        CancellationToken cancellationToken)
    {
        var customerId = _currentUser.UserId;
        if (customerId is null)
            return Result<Guid>.Failure(new Error(
                "ProductReview.AuthenticationRequired",
                "Sign in as a customer to write a review."));

        var productId = ProductId.Create(request.ProductId);
        var product = await _productRepository.GetByIdAsync(productId, cancellationToken);
        if (product is null || product.IsDeleted)
            return Result<Guid>.Failure(ProductErrors.NotFound);

        var orderId = OrderId.Create(request.OrderId);
        var order = await _orderRepository.GetByIdWithItemsAsync(orderId, cancellationToken);
        if (order is null ||
            order.UserId != customerId ||
            order.Status != OrderStatus.Delivered ||
            !order.Items.Any(item => item.ProductId == productId))
        {
            return Result<Guid>.Failure(new Error(
                "ProductReview.VerifiedPurchaseRequired",
                "Only customers who received this product in a delivered order can review it."));
        }

        if (await _reviewRepository.ExistsAsync(
            productId, customerId, orderId, cancellationToken))
        {
            return Result<Guid>.Failure(new Error(
                "ProductReview.AlreadySubmitted",
                "A review for this product and order has already been submitted."));
        }

        var reviewResult = ProductReview.Create(
            productId,
            customerId,
            orderId,
            request.Rating,
            request.Title,
            request.Comment);

        if (reviewResult.IsFailure)
            return Result<Guid>.Failure(reviewResult.Error);

        var review = reviewResult.Value!;
        await _reviewRepository.AddAsync(review, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<Guid>.Success(review.Id);
    }
}