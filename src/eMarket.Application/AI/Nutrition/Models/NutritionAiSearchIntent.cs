using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.AI.Nutrition.Models;

public sealed record NutritionAiSearchIntent(
    string? SearchTerm,
    NutritionProductCategory? Category,
    decimal? MinProtein,
    decimal? MaxSugar,
    decimal? MaxSalt,
    NutritionMeasurementBasis? MeasurementBasis,
    NutritionRankingPreference RankingPreference = NutritionRankingPreference.None);
