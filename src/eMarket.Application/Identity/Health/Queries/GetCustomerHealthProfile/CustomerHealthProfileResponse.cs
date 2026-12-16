using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Identity.Health;

namespace eMarket.Application.Identity.Health.Queries.GetCustomerHealthProfile;

public sealed record CustomerHealthProfileResponse(
    Guid UserId,
    bool HasActiveConsent,
    string? ConsentVersion,
    DateTime? ConsentGrantedAt,
    DateTime? ConsentRevokedAt,
    IReadOnlyCollection<AllergenType> Allergies,
    IReadOnlyCollection<DietaryPreference> DietaryPreferences,
    IReadOnlyCollection<NutritionGoal> NutritionGoals,
    DateTime CreatedAt,
    DateTime UpdatedAt);
