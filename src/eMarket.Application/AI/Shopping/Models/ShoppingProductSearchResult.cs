using eMarket.Domain.Common;

namespace eMarket.Application.AI.Shopping.Models;

public sealed record ShoppingProductSearchResult(
    IReadOnlyList<ShoppingProductItem> Products,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record ShoppingProductItem(
    Guid ProductId,
    string Name,
    string Description,
    string Sku,
    decimal Price,
    Currency Currency,
    string? ImageUrl,
    int StockQuantity,
    Guid BusinessId,
    Guid CategoryId);
