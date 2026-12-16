
using eMarket.Application.AI.Shopping.Models;
using eMarket.Application.Common.IRepositories;

namespace eMarket.Application.AI.Shopping.Services;

public sealed class ShoppingProductSearchService(
    IProductRepository productRepository)
{
    public async Task<ShoppingProductSearchResult> SearchAsync(
        ShoppingProductSearchCriteria criteria,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var (products, totalCount) =
            await productRepository.SearchShoppingProductsAsync(
                criteria,
                cancellationToken);

        var items = products
            .Select(product => new ShoppingProductItem(
                ProductId: product.Id.Value,
                Name: product.Name.Value,
                Description: product.Description.Value,
                Sku: product.Sku.Value,
                Price: product.Price.Amount,
                Currency: product.Price.Currency,
                ImageUrl: product.ImageUrl,
                StockQuantity: product.StockQuantity,
                BusinessId: product.BusinessId.Value,
                CategoryId: product.CategoryId.Value))
            .ToList();

        return new ShoppingProductSearchResult(
            Products: items,
            TotalCount: totalCount,
            Page: Math.Max(criteria.Page, 1),
            PageSize: Math.Clamp(criteria.PageSize, 1, 100));
    }
}
