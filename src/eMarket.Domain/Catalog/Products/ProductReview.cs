using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Identity;
using eMarket.Domain.Sales.Orders;
using eMarket.SharedKernel.Results;

namespace eMarket.Domain.Catalog.Products;

public sealed class ProductReview
{
    private ProductReview() { }

    private ProductReview(
        ProductId productId,
        UserId customerId,
        OrderId orderId,
        int rating,
        string? title,
        string comment)
    {
        Id = Guid.NewGuid();
        ProductId = productId;
        CustomerId = customerId;
        OrderId = orderId;
        Rating = rating;
        Title = title;
        Comment = comment;
        CreatedAt = DateTime.UtcNow;
    }

    public Guid Id { get; private set; }
    public ProductId ProductId { get; private set; } = default!;
    public UserId CustomerId { get; private set; } = default!;
    public OrderId OrderId { get; private set; } = default!;
    public int Rating { get; private set; }
    public string? Title { get; private set; }
    public string Comment { get; private set; } = string.Empty;
    public DateTime CreatedAt { get; private set; }

    public static Result<ProductReview> Create(
        ProductId productId,
        UserId customerId,
        OrderId orderId,
        int rating,
        string? title,
        string comment)
    {
        if (orderId.Value == Guid.Empty)
            return Result<ProductReview>.Failure(new Error(
                "ProductReview.InvalidOrder",
                "A valid delivered order is required."));

        if (rating is < 1 or > 5)
            return Result<ProductReview>.Failure(new Error(
                "ProductReview.InvalidRating",
                "Rating must be between 1 and 5."));

        if (string.IsNullOrWhiteSpace(comment) ||
            comment.Trim().Length < 10 ||
            comment.Trim().Length > 2000)
            return Result<ProductReview>.Failure(new Error(
                "ProductReview.InvalidComment",
                "Review text must contain between 10 and 2000 characters."));

        var normalizedTitle = string.IsNullOrWhiteSpace(title) ? null : title.Trim();
        if (normalizedTitle?.Length > 120)
            return Result<ProductReview>.Failure(new Error(
                "ProductReview.InvalidTitle",
                "Review title cannot exceed 120 characters."));

        return Result<ProductReview>.Success(new ProductReview(
            productId,
            customerId,
            orderId,
            rating,
            normalizedTitle,
            comment.Trim()));
    }
}