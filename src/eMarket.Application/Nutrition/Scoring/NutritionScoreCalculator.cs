
using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.Nutrition.Scoring;

public sealed class NutritionScoreCalculator
{
    private readonly NutriScoreFoodCalculator _foodCalculator = new();
    private readonly NutriScoreBeverageCalculator _beverageCalculator = new();
    private readonly NutriScoreFatsCalculator _fatsCalculator = new();

    public NutritionScoreResult Calculate(ProductNutritionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        var reasons = new List<string>();
        var missingData = new List<string>();

        if (!profile.IsVerified)
            reasons.Add("Nutrition data is not verified.");

        if (!NutriScoreAlgorithmRules.IsSupportedCategory(profile.ProductCategory.ToString()))
        {
            reasons.Add("The official category-specific rules for this product type are not implemented; no score is returned.");
        }

        var isBeverage = NutriScoreAlgorithmRules.IsBeverage(
            profile.ProductCategory.ToString());
        var isFats = profile.ProductCategory is NutritionProductCategory.FatsAndOils or NutritionProductCategory.NutsAndSeeds;

        var expectedBasis = isBeverage ? NutritionMeasurementBasis.Per100Milliliters : NutritionMeasurementBasis.Per100Grams;
        if (profile.MeasurementBasis != expectedBasis)
            reasons.Add($"The selected Nutri-Score category requires values measured {expectedBasis}.");

        if (reasons.Count > 0)
        {
            return CreateResult(profile, reasons, missingData);
        }

        if (isBeverage && profile.IsWater is null)
        {
            reasons.Add("Beverage subtype is unknown; water classification is required before scoring.");
            missingData.Add("trusted water/non-water classification");
            return CreateResult(profile, reasons, missingData);
        }

        if (isBeverage && profile.IsWater == true)
        {
            reasons.Add("Official 2023 water-specific grade applied from an explicitly classified, verified water product.");
            return new NutritionScoreResult(true, 0m, "A", NutriScoreAlgorithmRules.Version, profile.ProductCategory.ToString(), reasons, missingData);
        }

        var hasRequiredData = isBeverage
            ? _beverageCalculator.HasRequiredData(profile)
            : isFats
                ? _fatsCalculator.HasRequiredData(profile)
                : _foodCalculator.HasRequiredData(profile);

        if (!hasRequiredData)
        {
            var required = isBeverage
                ? new[] { "energy", "sugars", "saturated fat", "salt", "protein", "fiber", "fruit/vegetable/legume percentage", "non-nutritive sweetener presence" }
                : isFats
                    ? new[] { "total fat", "sugars", "saturated fat", "salt", "protein", "fiber", "fruit/vegetable/legume percentage" }
                    : new[] { "energy", "sugars", "saturated fat", "salt", "protein", "fiber", "fruit/vegetable/legume percentage" };
            var values = new Dictionary<string, decimal?>
            {
                ["energy"] = profile.EnergyKcal, ["total fat"] = profile.Fat, ["sugars"] = profile.Sugars, ["saturated fat"] = profile.SaturatedFat,
                ["salt"] = profile.Salt, ["protein"] = profile.Protein, ["fiber"] = profile.Fiber,
                ["fruit/vegetable/legume percentage"] = profile.FruitVegetableLegumePercentage
            };
            missingData.AddRange(required.Where(key => values.TryGetValue(key, out var value) ? value is null : profile.ContainsNonNutritiveSweeteners is null));

            return CreateResult(profile, reasons, missingData);
        }

        var score = isBeverage
            ? _beverageCalculator.CalculateScore(profile)
            : isFats
                ? _fatsCalculator.CalculateScore(profile)
                : _foodCalculator.CalculateScore(profile);
        var grade = isBeverage
            ? NutriScoreGradeMapper.MapBeverageGrade(score)
            : isFats
                ? NutriScoreGradeMapper.MapFatsGrade(score)
                : NutriScoreGradeMapper.MapFoodGrade(score);
        reasons.Add("Calculated with the 2023 official algorithm thresholds for the supported category; not a health suitability recommendation.");

        return new NutritionScoreResult(
            true,
            score,
            grade,
            NutriScoreAlgorithmRules.Version,
            profile.ProductCategory.ToString(),
            reasons,
            missingData);
    }

    private static NutritionScoreResult CreateResult(
        ProductNutritionProfile profile,
        List<string> reasons,
        List<string> missingData)
    {
        return new NutritionScoreResult(
            false,
            null,
            null,
            NutriScoreAlgorithmRules.Version,
            profile.ProductCategory.ToString(),
            reasons,
            missingData);
    }
}
