
using eMarket.Domain.Common;

namespace eMarket.Application.AI.Shopping.Models;

public sealed record ShoppingAiSearchIntent(
    string? SearchTerm = null,
    string? CategoryName = null,
    decimal? MinPrice = null,
    decimal? MaxPrice = null,
    Currency? Currency = null,
    bool InStockOnly = true,
    string? SortBy = "price",
    bool SortDescending = false);
