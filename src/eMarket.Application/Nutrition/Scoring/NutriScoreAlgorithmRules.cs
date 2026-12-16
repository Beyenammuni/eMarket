namespace eMarket.Application.Nutrition.Scoring;

internal static class NutriScoreAlgorithmRules
{
    public const string Version = "2023";

    public static bool IsSupportedCategory(string category)
    {
        return category is
            "GeneralFood" or
            "Cheese" or
            "RedMeat" or
            "FatsAndOils" or
            "NutsAndSeeds" or
            "Beverage";
    }

    public static bool IsBeverage(string category)
        => category == "Beverage";
}
