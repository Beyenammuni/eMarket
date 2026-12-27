using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Identity;
using eMarket.Domain.Sales.Orders;

namespace eMarket.Application.Common.IRepositories;

public interface IProductReviewRepository
{
    Task<bool> ExistsAsync(
        ProductId productId,
        UserId customerId,
        OrderId orderId,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        ProductReview review,
        CancellationToken cancellationToken = default);

    Task<(List<ProductReview> Items, int TotalCount, decimal AverageRating)> GetPagedByProductAsync(
        ProductId productId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);
}