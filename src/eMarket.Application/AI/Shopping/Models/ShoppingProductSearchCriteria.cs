using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Common;

namespace eMarket.Application.AI.Shopping.Models;

public sealed record ShoppingProductSearchCriteria(
    string? SearchTerm = null,
    CategoryId? CategoryId = null,
    BusinessId? BusinessId = null,
    decimal? MinPrice = null,
    decimal? MaxPrice = null,
    Currency? Currency = null,
    bool InStockOnly = true,
    string? SortBy = "price",
    bool SortDescending = false,
    int Page = 1,
    int PageSize = 20);
