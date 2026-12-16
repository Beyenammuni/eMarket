namespace eMarket.Application.Nutrition.Suitability;

public sealed record NutritionSuitabilityResult(
    NutritionSuitabilityStatus Status,
    IReadOnlyCollection<string> Reasons,
    IReadOnlyCollection<string> MissingData);
