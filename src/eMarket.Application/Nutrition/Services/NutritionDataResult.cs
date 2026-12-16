using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.Nutrition.Services;

public sealed record NutritionDataResult
{
    public required string ProductName { get; init; }
    public string? Brand { get; init; }
    public string? Barcode { get; init; }

    // Nutrition values per 100g or 100ml
    public required NutritionMeasurementBasis MeasurementBasis { get; init; }
    public IReadOnlyCollection<string> CategoriesTags { get; init; } = [];
    public decimal? EnergyKcal { get; init; }
    public decimal? Protein { get; init; }
    public decimal? Carbohydrates { get; init; }
    public decimal? Sugars { get; init; }
    public decimal? Fat { get; init; }
    public decimal? SaturatedFat { get; init; }
    public decimal? Fiber { get; init; }
    public decimal? Salt { get; init; }
    public decimal? SodiumMg { get; init; }

    public string? Ingredients { get; init; }

    // Data provenance
    public required string SourceName { get; init; }
    public string? SourceUrl { get; init; }
    public DateTime RetrievedAtUtc { get; init; }
    // Structured ingredient classification from the provider
    public IReadOnlyCollection<string> IngredientAnalysisTags { get; init; } = [];
    // Product labels and dietary claims provided by the source.
    public IReadOnlyCollection<string> LabelsTags { get; init; } = [];

    // Allergen information
    public IReadOnlyCollection<string> AllergenTags { get; init; } = [];

    // Possible traces and cross-contamination information
    public IReadOnlyCollection<string> TracesTags { get; init; } = [];
}
