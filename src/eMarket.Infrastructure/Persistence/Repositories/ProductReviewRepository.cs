using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Identity;
using eMarket.Domain.Sales.Orders;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Infrastructure.Persistence.Repositories;

public sealed class ProductReviewRepository : IProductReviewRepository
{
    private readonly AppDbContext _context;

    public ProductReviewRepository(AppDbContext context) => _context = context;

    public Task<bool> ExistsAsync(
        ProductId productId,
        UserId customerId,
        OrderId orderId,
        CancellationToken cancellationToken = default)
        => _context.ProductReviews.AnyAsync(
            x => x.ProductId == productId &&
                 x.CustomerId == customerId &&
                 x.OrderId == orderId,
            cancellationToken);

    public async Task AddAsync(
        ProductReview review,
        CancellationToken cancellationToken = default)
    {
        await _context.ProductReviews.AddAsync(review, cancellationToken);
    }

    public async Task<(List<ProductReview> Items, int TotalCount, decimal AverageRating)>
        GetPagedByProductAsync(
            ProductId productId,
            int page,
            int pageSize,
            CancellationToken cancellationToken = default)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 50);

        var query = _context.ProductReviews
            .AsNoTracking()
            .Where(x => x.ProductId == productId);

        var totalCount = await query.CountAsync(cancellationToken);
        var averageRating = await query
            .AverageAsync(x => (decimal?)x.Rating, cancellationToken) ?? 0m;

        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, totalCount, decimal.Round(averageRating, 2));
    }
}