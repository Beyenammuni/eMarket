
using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.Nutrition.Scoring;

internal sealed class NutriScoreFoodCalculator
{
    public bool HasRequiredData(ProductNutritionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return profile.EnergyKcal.HasValue
            && profile.Sugars.HasValue
            && profile.SaturatedFat.HasValue
            && profile.Salt.HasValue
            && profile.Fiber.HasValue
            && profile.Protein.HasValue
            && profile.FruitVegetableLegumePercentage.HasValue;
    }

    public decimal CalculateEnergyKj(ProductNutritionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        return profile.EnergyKcal!.Value * 4.184m;
    }

    public int CalculateNegativePoints(ProductNutritionProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);

        if (!HasRequiredData(profile))
            throw new InvalidOperationException(
                "Required nutrition data is incomplete.");

        var energyKj = CalculateEnergyKj(profile);
        var saturatedFat = profile.SaturatedFat!.Value;
        var sugars = profile.Sugars!.Value;
        var salt = profile.Salt!.Value;

        return CalculatePoints(energyKj, 335m, 10)
             + CalculatePoints(saturatedFat, 1m, 10)
             + CalculateThresholdPoints(sugars, [3.4m, 6.8m, 10m, 14m, 17m, 20m, 24m, 27m, 31m, 34m, 37m, 41m, 44m, 48m, 51m])
             + CalculatePoints(salt, 0.2m, 20);
    }
public int CalculatePositivePoints(ProductNutritionProfile profile)
{
    ArgumentNullException.ThrowIfNull(profile);

    if (!HasRequiredData(profile))
        throw new InvalidOperationException(
            "Required nutrition data is incomplete.");

    var fiberPoints = CalculateThresholdPoints(
        profile.Fiber!.Value,
        [3.0m, 4.1m, 5.2m, 6.3m, 7.4m]);

    var proteinPoints = CalculateThresholdPoints(
        profile.Protein!.Value,
        [2.4m, 4.8m, 7.2m, 9.6m, 12m, 14m, 17m]);

    var fruitVegetablePoints = CalculateFruitVegetablePoints(profile.FruitVegetableLegumePercentage!.Value);

    if (profile.ProductCategory == NutritionProductCategory.RedMeat)
        proteinPoints = Math.Min(proteinPoints, 2);

    return fiberPoints + proteinPoints + fruitVegetablePoints;
}

public int CalculateScore(ProductNutritionProfile profile)
{
    ArgumentNullException.ThrowIfNull(profile);

    var negativePoints = CalculateNegativePoints(profile);
    var positivePoints = CalculatePositivePoints(profile);

    var isCheese =
        profile.ProductCategory == NutritionProductCategory.Cheese;

    if (negativePoints >= 11 && !isCheese)
    {
        var fiberPoints = CalculateThresholdPoints(
            profile.Fiber!.Value,
            [3.0m, 4.1m, 5.2m, 6.3m, 7.4m]);

        var fruitVegetablePoints = CalculateFruitVegetablePoints(profile.FruitVegetableLegumePercentage!.Value);

        return negativePoints - fiberPoints - fruitVegetablePoints;
    }

    return negativePoints - positivePoints;
}

internal static int CalculateThresholdPoints(
    decimal value,
    decimal[] thresholds)
{
    return thresholds.Count(threshold => value > threshold);
}

internal static int CalculateFruitVegetablePoints(decimal percentage) => percentage switch
{
    > 80m => 5,
    > 60m => 2,
    > 40m => 1,
    _ => 0
};

    private static int CalculatePoints(
        decimal value,
        decimal step,
        int maximumPoints)
    {
        if (value <= 0)
            return 0;

        return Math.Min(
            (int)Math.Ceiling(value / step) - 1,
            maximumPoints);
    }
}
