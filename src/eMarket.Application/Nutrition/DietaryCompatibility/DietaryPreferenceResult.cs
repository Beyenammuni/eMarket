using eMarket.Domain.Identity.Health;

namespace eMarket.Application.Nutrition.DietaryCompatibility;

public sealed record DietaryPreferenceResult(
    DietaryPreference Preference,
    DietaryCompatibilityStatus Status,
    string? Source);
