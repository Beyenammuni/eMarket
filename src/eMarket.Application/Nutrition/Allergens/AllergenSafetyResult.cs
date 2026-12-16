namespace eMarket.Application.Nutrition.Allergens;

public sealed record AllergenSafetyResult(
    AllergenSafetyStatus Status,
    IReadOnlyCollection<AllergenConflictResult> Conflicts);
