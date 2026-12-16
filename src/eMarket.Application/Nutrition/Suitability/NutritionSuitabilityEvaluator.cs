
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Identity.Health;

namespace eMarket.Application.Nutrition.Suitability;

public sealed class NutritionSuitabilityEvaluator
{
    public NutritionSuitabilityResult Evaluate(
        ProductNutritionProfile? nutrition,
        CustomerHealthProfile healthProfile)
    {
        ArgumentNullException.ThrowIfNull(healthProfile);

        if (!healthProfile.HasActiveConsent)
        {
            return new(
                NutritionSuitabilityStatus.InsufficientData,
                ["Active health profile consent is required."],
                []);
        }

        if (nutrition is null || !nutrition.IsVerified)
        {
            return new(
                NutritionSuitabilityStatus.InsufficientData,
                ["Verified nutrition data is unavailable."],
                []);
        }

        var reasons = new List<string>();
        var missingData = new List<string>();

        foreach (var goal in healthProfile.NutritionGoals)
        {
            switch (goal)
            {
                case NutritionGoal.ManageCalorieIntake:
                    CheckAvailability(
                        nutrition.EnergyKcal,
                        "EnergyKcal",
                        "Calorie information is missing.",
                        "Calorie data is available; calorie suitability has not been determined.",
                        reasons,
                        missingData);
                    break;

                case NutritionGoal.IncreaseProtein:
                    CheckAvailability(
                        nutrition.Protein,
                        "Protein",
                        "Protein information is missing.",
                        "Protein data is available; protein suitability has not been determined.",
                        reasons,
                        missingData);
                    break;

                case NutritionGoal.IncreaseFiber:
                    CheckAvailability(
                        nutrition.Fiber,
                        "Fiber",
                        "Fiber information is missing.",
                        "Fiber data is available; fiber suitability has not been determined.",
                        reasons,
                        missingData);
                    break;

                case NutritionGoal.ReduceAddedSugar:
                    CheckAvailability(
                        nutrition.AddedSugars,
                        "AddedSugars",
                        "Added sugar information is missing.",
                        "Added sugar data is available; sugar suitability has not been determined.",
                        reasons,
                        missingData);
                    break;

                case NutritionGoal.ReduceSodium:
                    CheckAvailability(
                        nutrition.SodiumMg,
                        "SodiumMg",
                        "Sodium information is missing.",
                        "Sodium data is available; sodium suitability has not been determined.",
                        reasons,
                        missingData);
                    break;

                case NutritionGoal.BalancedNutrition:
                    CheckBalancedNutrition(
                        nutrition,
                        reasons,
                        missingData);
                    break;
            }
        }

        var status = DetermineStatus(reasons, missingData);

        return new(
            status,
            reasons.Distinct().ToList(),
            missingData.Distinct().ToList());
    }

    private static void CheckAvailability(
        decimal? value,
        string field,
        string missingMessage,
        string availableMessage,
        List<string> reasons,
        List<string> missingData)
    {
        if (value is null)
        {
            missingData.Add(missingMessage);
            return;
        }

        reasons.Add(availableMessage);
    }

    private static void CheckBalancedNutrition(
        ProductNutritionProfile nutrition,
        List<string> reasons,
        List<string> missingData)
    {
        var requiredValues = new Dictionary<string, decimal?>
        {
            ["Protein"] = nutrition.Protein,
            ["Carbohydrates"] = nutrition.Carbohydrates,
            ["Fat"] = nutrition.Fat,
            ["Fiber"] = nutrition.Fiber
        };

        foreach (var item in requiredValues)
        {
            if (item.Value is null)
            {
                missingData.Add($"{item.Key} information is missing.");
            }
        }

        if (requiredValues.Values.All(x => x is not null))
        {
            reasons.Add(
                "Macronutrient and fiber data is available; balanced nutrition suitability has not been determined.");
        }
    }

    private static NutritionSuitabilityStatus DetermineStatus(
        List<string> reasons,
        List<string> missingData)
    {
        if (reasons.Count == 0)
            return NutritionSuitabilityStatus.InsufficientData;

        if (missingData.Count > 0)
            return NutritionSuitabilityStatus.PartiallyEvaluable;

        return NutritionSuitabilityStatus.Evaluable;
    }
}
