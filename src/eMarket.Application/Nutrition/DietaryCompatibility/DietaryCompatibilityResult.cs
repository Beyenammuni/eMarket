namespace eMarket.Application.Nutrition.DietaryCompatibility;

public sealed record DietaryCompatibilityResult(
    IReadOnlyCollection<DietaryPreferenceResult> Preferences);
