
using eMarket.Application.Nutrition.Services;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.Mapping;

public static class NutritionDataMapper
{
    public static ProductNutritionProfile? Map(
        ProductId productId,
        NutritionDataResult data)
    {
        ArgumentNullException.ThrowIfNull(productId);
        ArgumentNullException.ThrowIfNull(data);

        if (data.EnergyKcal is null &&
            data.Protein is null &&
            data.Carbohydrates is null &&
            data.Sugars is null &&
            data.Fat is null &&
            data.SaturatedFat is null &&
            data.Fiber is null &&
            data.Salt is null &&
            data.SodiumMg is null)
        {
            return null;
        }

        var profile = ProductNutritionProfile.Create(
            productId: productId,
            measurementBasis: data.MeasurementBasis,
            productCategory: MapProductCategory(data.CategoriesTags),
            energyKcal: data.EnergyKcal,
            protein: data.Protein,
            carbohydrates: data.Carbohydrates,
            sugars: data.Sugars,
            addedSugars: null,
            fat: data.Fat,
            saturatedFat: data.SaturatedFat,
            transFat: null,
            fiber: data.Fiber,
            salt: data.Salt,
            sodiumMg: data.SodiumMg,
            potassiumMg: null,
            phosphorusMg: null,
            cholesterolMg: null,
            ingredients: data.Ingredients,
            dataSource: data.SourceName, fruitVegetableLegumePercentage: null,
            containsNonNutritiveSweeteners: null,
            isWater: MapWaterClassification(data.CategoriesTags)
            );

        profile.SetImportProvenance(
            data.Barcode,
            data.SourceUrl,
            data.RetrievedAtUtc);

        return profile;
    }

    private static bool? MapWaterClassification(IReadOnlyCollection<string> categoriesTags)
    {
        var tags = categoriesTags.Select(x => x.Trim().ToLowerInvariant()).ToArray();

        if (tags.Any(x => x.EndsWith(":waters", StringComparison.Ordinal) || x == "waters"))
            return true;

        if (tags.Any(x => x.Contains("beverages")))
            return false;

        return null;
    }

    private static NutritionProductCategory MapProductCategory(
        IReadOnlyCollection<string> categoriesTags)
    {
        var tags = categoriesTags
            .Select(x => x.Trim().ToLowerInvariant())
            .ToArray();

        if (tags.Any(x => x.Contains("beverages")))
            return NutritionProductCategory.Beverage;

        if (tags.Any(x => x.Contains("cheeses")))
            return NutritionProductCategory.Cheese;

        if (tags.Any(x =>
                x.Contains("red-meat") ||
                x.Contains("beef") ||
                x.Contains("lamb") ||
                x.Contains("pork")))
            return NutritionProductCategory.RedMeat;

        if (tags.Any(x =>
                x.Contains("fats") ||
                x.Contains("oils")))
            return NutritionProductCategory.FatsAndOils;

        if (tags.Any(x =>
                x.Contains("nuts") ||
                x.Contains("seeds")))
            return NutritionProductCategory.NutsAndSeeds;

        if (tags.Any(x =>
                x.Contains("foods")))
            return NutritionProductCategory.GeneralFood;

        return NutritionProductCategory.Other;
    }
}
