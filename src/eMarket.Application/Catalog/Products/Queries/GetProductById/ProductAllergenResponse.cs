using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.Catalog.Products.Queries.GetProductById;

public sealed record ProductAllergenResponse(
    AllergenType Allergen,
    AllergenPresence Presence);
