
namespace eMarket.Application.Nutrition.Services;

public sealed record NutritionProductSearchResult(
    Guid ProductId,
    Guid BusinessId,
    string Name,
    decimal Price,
    int StockQuantity,
    bool HasNutritionData,
    string? DataSource,
    bool IsNutritionDataVerified,
    decimal? EnergyKcal,
    decimal? Protein,
    decimal? Carbohydrates,
    decimal? Sugars,
    decimal? AddedSugars,
    decimal? Fat,
    decimal? SaturatedFat,
    decimal? Fiber,
    decimal? Salt,
    string? MeasurementBasis,
    string? ProductCategory,
    IReadOnlyCollection<string> Allergens,
    IReadOnlyCollection<string> DietaryClassifications);
