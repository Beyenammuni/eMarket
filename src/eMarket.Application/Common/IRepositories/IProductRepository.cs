
using eMarket.Application.AI.Shopping.Models;
using eMarket.Application.Nutrition.Services;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;

namespace eMarket.Application.Common.IRepositories;

public interface IProductRepository
{
    Task<Product?> GetByIdAsync(
        ProductId id,
        CancellationToken cancellationToken = default);

    Task<Product?> GetByIdAsync(
        ProductId id,
        BusinessId businessId,
        CancellationToken cancellationToken = default);

    Task<bool> ExistsAsync(
        BusinessId businessId,
        ProductName name,
        ProductId? excludedId = null,
        CancellationToken cancellationToken = default);

    Task AddAsync(
        Product product,
        CancellationToken cancellationToken = default);

    Task<List<Product>> GetAllAsync(
        CancellationToken cancellationToken = default);

    Task<(List<Product> Items, int TotalCount)> GetPagedAsync(
        int page,
        int pageSize,
        string? search,
        BusinessId? businessId,
        CategoryId? categoryId,
        string? sortBy,
        bool sortDescending,
        CancellationToken cancellationToken = default,
        bool activeOnly = false,
        bool inStockOnly = false,
        Guid? branchId = null);

    Task<IReadOnlyCollection<ProductStockAvailability>> GetStockAvailabilityAsync(
        IReadOnlyCollection<ProductId> productIds,
        Guid? branchId = null,
        CancellationToken cancellationToken = default);

    Task<List<Product>> GetByIdsAsync(
        IReadOnlyCollection<ProductId> ids,
        BusinessId businessId,
        CancellationToken cancellationToken = default);

    Task<(List<Product> Items, int TotalCount)> SearchNutritionProductsAsync(
        NutritionProductSearchCriteria criteria,
        CancellationToken cancellationToken = default);
    Task<(List<Product> Items, int TotalCount)> SearchShoppingProductsAsync(
    ShoppingProductSearchCriteria criteria,
    CancellationToken cancellationToken = default);
}


public sealed record ProductStockAvailability(
    Guid ProductId,
    Guid? VariantId,
    int AvailableQuantity);
