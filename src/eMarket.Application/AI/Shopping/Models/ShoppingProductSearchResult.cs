using eMarket.Domain.Common;
using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.AI.Shopping.Models;

public sealed record ShoppingProductSearchResult(
    IReadOnlyList<ShoppingProductItem> Products,
    int TotalCount,
    int Page,
    int PageSize);

public sealed record ShoppingProductItem(
    Guid ProductId,
    string Name,
    string Description,
    string Sku,
    decimal Price,
    Currency Currency,
    string? ImageUrl,
    int StockQuantity,
    Guid BusinessId,
    Guid CategoryId,
    ShoppingProductNutrition? Nutrition = null,
    ShoppingProductPackage? Package = null,
    string AllergenInformationStatus = "Unknown",
    IReadOnlyList<ShoppingProductAllergen>? Allergens = null,
    IReadOnlyList<ShoppingProductDietaryClassification>? DietaryClassifications = null);

public sealed record ShoppingProductNutrition(
    bool IsVerified,
    NutritionMeasurementBasis MeasurementBasis,
    decimal? EnergyKcal,
    decimal? Protein,
    decimal? AddedSugars,
    decimal? Fiber,
    decimal? SodiumMg);

public sealed record ShoppingProductPackage(
    decimal NetAmount,
    PackageMeasurementUnit Unit,
    int UnitsPerPackage,
    decimal? EdibleFraction);

public sealed record ShoppingProductAllergen(string Allergen, string Presence);

public sealed record ShoppingProductDietaryClassification(string Type, string Status);
