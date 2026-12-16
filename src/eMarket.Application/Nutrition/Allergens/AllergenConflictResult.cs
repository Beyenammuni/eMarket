using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.Nutrition.Allergens;

public sealed record AllergenConflictResult(
    AllergenType Allergen,
    AllergenPresence Presence);
