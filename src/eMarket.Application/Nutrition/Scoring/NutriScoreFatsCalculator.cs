using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.Nutrition.Scoring;

/// <summary>2023 Nutri-Score algorithm for fats, oils, nuts and seeds.</summary>
internal sealed class NutriScoreFatsCalculator
{
    public bool HasRequiredData(ProductNutritionProfile p) =>
        p.Fat.HasValue && p.Sugars.HasValue && p.SaturatedFat.HasValue && p.Salt.HasValue &&
        p.Protein.HasValue && p.Fiber.HasValue && p.FruitVegetableLegumePercentage.HasValue &&
        (p.Fat.Value > 0m || p.SaturatedFat.Value == 0m);

    public int CalculateScore(ProductNutritionProfile p)
    {
        if (!HasRequiredData(p))
            throw new InvalidOperationException("Required fats-category nutrition data is incomplete.");

        var fat = p.Fat!.Value;
        var saturates = p.SaturatedFat!.Value;
        var ratioPercent = fat == 0m ? 0m : saturates / fat * 100m;
        var negative = Points(saturates * 37m, 120m, 10)
            + NutriScoreFoodCalculator.CalculateThresholdPoints(p.Sugars!.Value, [3.4m, 6.8m, 10m, 14m, 17m, 20m, 24m, 27m, 31m, 34m, 37m, 41m, 44m, 48m, 51m])
            + BandPoints(ratioPercent, [10m, 16m, 22m, 28m, 34m, 40m, 46m, 52m, 58m, 64m])
            + NutriScoreFoodCalculator.CalculateThresholdPoints(p.Salt!.Value, [0.2m, 0.4m, 0.6m, 0.8m, 1m, 1.2m, 1.4m, 1.6m, 1.8m, 2m, 2.2m, 2.4m, 2.6m, 2.8m, 3m, 3.2m, 3.4m, 3.6m, 3.8m, 4m]);
        var fiber = NutriScoreFoodCalculator.CalculateThresholdPoints(p.Fiber!.Value, [3m, 4.1m, 5.2m, 6.3m, 7.4m]);
        var protein = NutriScoreFoodCalculator.CalculateThresholdPoints(p.Protein!.Value, [2.4m, 4.8m, 7.2m, 9.6m, 12m, 14m, 17m]);
        var fvl = NutriScoreFoodCalculator.CalculateFruitVegetablePoints(p.FruitVegetableLegumePercentage!.Value);

        // Official fats category protein cap: count protein only below 7 negative points.
        return negative < 7 ? negative - fiber - protein - fvl : negative - fiber - fvl;
    }

    private static int Points(decimal value, decimal step, int max) =>
        value <= 0m ? 0 : Math.Min((int)Math.Ceiling(value / step) - 1, max);

    private static int BandPoints(decimal value, decimal[] upperBounds)
    {
        for (var i = 0; i < upperBounds.Length; i++)
        {
            if (value < upperBounds[i])
                return i;
        }

        return upperBounds.Length;
    }
}
