
using eMarket.Application.Nutrition.Allergens;
using eMarket.Application.Nutrition.Suitability;
using eMarket.Application.Nutrition.DietaryCompatibility;
using eMarket.Application.Nutrition.Scoring;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Identity.Health;

namespace eMarket.Application.Nutrition.Services;

public sealed class ProductNutritionAnalysisService(
    AllergenSafetyEvaluator allergenEvaluator,
    NutritionSuitabilityEvaluator suitabilityEvaluator,
    DietaryCompatibilityEvaluator dietaryCompatibilityEvaluator,
    NutritionScoreCalculator nutritionScoreCalculator)
{
    public ProductNutritionAnalysisResult Analyze(
        Product product,
        CustomerHealthProfile healthProfile)
    {
        ArgumentNullException.ThrowIfNull(product);
        ArgumentNullException.ThrowIfNull(healthProfile);

        var allergenSafety = allergenEvaluator.Evaluate(
            product,
            healthProfile);

        var nutritionSuitability = suitabilityEvaluator.Evaluate(
            product.NutritionProfile,
            healthProfile);

        var dietaryCompatibility = dietaryCompatibilityEvaluator.Evaluate(
            product,
            healthProfile);

        var nutritionScore = product.NutritionProfile is null
            ? null
            : nutritionScoreCalculator.Calculate(
                product.NutritionProfile);

        return new ProductNutritionAnalysisResult(
            allergenSafety,
            nutritionSuitability,
            dietaryCompatibility,
            nutritionScore);
    }
}
