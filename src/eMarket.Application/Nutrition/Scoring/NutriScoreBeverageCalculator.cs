using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.Nutrition.Scoring;

internal sealed class NutriScoreBeverageCalculator
{
    public bool HasRequiredData(ProductNutritionProfile profile)
    {
        return profile.EnergyKcal.HasValue
            && profile.Sugars.HasValue
            && profile.SaturatedFat.HasValue
            && profile.Salt.HasValue
            && profile.Fiber.HasValue
            && profile.Protein.HasValue
            && profile.FruitVegetableLegumePercentage.HasValue
            && profile.ContainsNonNutritiveSweeteners.HasValue;
    }

    public int CalculateScore(ProductNutritionProfile p)
    {
        var energyKj = p.EnergyKcal!.Value * 4.184m;
        var negative = EnergyPoints(energyKj) + SugarPoints(p.Sugars!.Value)
            + NutriScoreFoodCalculator.CalculateThresholdPoints(p.SaturatedFat!.Value, [1m, 2m, 3m, 4m, 5m, 6m, 7m, 8m, 9m, 10m])
            + NutriScoreFoodCalculator.CalculateThresholdPoints(p.Salt!.Value, [0.2m, 0.4m, 0.6m, 0.8m, 1m, 1.2m, 1.4m, 1.6m, 1.8m, 2m, 2.2m, 2.4m, 2.6m, 2.8m, 3m, 3.2m, 3.4m, 3.6m, 3.8m, 4m])
            + (p.ContainsNonNutritiveSweeteners == true ? 4 : 0);
        var positive = NutriScoreFoodCalculator.CalculateThresholdPoints(p.Protein!.Value, [1.2m, 1.5m, 1.8m, 2.1m, 2.4m, 2.7m, 3m])
            + NutriScoreFoodCalculator.CalculateThresholdPoints(p.Fiber!.Value, [3m, 4.1m, 5.2m, 6.3m, 7.4m])
            + BeverageFruitVegetablePoints(p.FruitVegetableLegumePercentage!.Value);
        return negative - positive;
    }

    private static int EnergyPoints(decimal value) => value switch { <= 30m => 0, <= 90m => 1, <= 150m => 2, <= 210m => 3, <= 240m => 4, <= 270m => 5, <= 300m => 6, <= 330m => 7, <= 360m => 8, <= 390m => 9, _ => 10 };
    private static int SugarPoints(decimal value) => value switch { <= 0.5m => 0, <= 2m => 1, <= 3.5m => 2, <= 5m => 3, <= 6m => 4, <= 7m => 5, <= 8m => 6, <= 9m => 7, <= 10m => 8, <= 11m => 9, _ => 10 };
    private static int BeverageFruitVegetablePoints(decimal value) => value switch { > 80m => 6, > 60m => 4, > 40m => 2, _ => 0 };
}
