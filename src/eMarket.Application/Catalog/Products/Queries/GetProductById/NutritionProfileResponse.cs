using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.Catalog.Products.Queries.GetProductById;

public sealed record NutritionProfileResponse(
    NutritionMeasurementBasis MeasurementBasis,
    decimal? EnergyKcal,
    decimal? Protein,
    decimal? Carbohydrates,
    decimal? Sugars,
    decimal? AddedSugars,
    decimal? Fat,
    decimal? SaturatedFat,
    decimal? TransFat,
    decimal? Fiber,
    decimal? Salt,
    decimal? SodiumMg,
    decimal? PotassiumMg,
    decimal? PhosphorusMg,
    decimal? CholesterolMg,
    string? Ingredients,
    string? DataSource,
    bool IsVerified,
    DateTime? LastVerifiedAt);
