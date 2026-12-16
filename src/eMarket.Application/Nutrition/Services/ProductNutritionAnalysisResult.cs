
using eMarket.Application.Nutrition.Allergens;
using eMarket.Application.Nutrition.Suitability;
using eMarket.Application.Nutrition.DietaryCompatibility;
using eMarket.Application.Nutrition.Scoring;

namespace eMarket.Application.Nutrition.Services;

public sealed record ProductNutritionAnalysisResult(
    AllergenSafetyResult AllergenSafety,
    NutritionSuitabilityResult NutritionSuitability,
    DietaryCompatibilityResult DietaryCompatibility,
    NutritionScoreResult? NutritionScore);
