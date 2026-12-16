using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Application.AI.Nutrition.Models;

namespace eMarket.Application.Nutrition.Services;

public sealed record NutritionProductSearchCriteria(
    string? SearchTerm = null,
    NutritionProductCategory? Category = null,
    decimal? MinProtein = null,
    decimal? MaxSugar = null,
    decimal? MaxSalt = null,
    bool InStockOnly = true,
    int Page = 1,
    int PageSize = 20,
    NutritionMeasurementBasis? MeasurementBasis = null,
    bool VerifiedOnly = true,
    NutritionRankingPreference RankingPreference = NutritionRankingPreference.None);
