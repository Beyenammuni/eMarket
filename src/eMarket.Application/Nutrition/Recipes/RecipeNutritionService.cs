using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Nutrition.Recipes;
namespace eMarket.Application.Nutrition.Recipes;
public sealed class RecipeNutritionService(IProductRepository products)
{
    public async Task<RecipeNutritionCalculation> CalculateAsync(Recipe recipe, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        decimal kcal = 0, protein = 0, carbs = 0, fat = 0;
        var missing = new List<Guid>();
        foreach (var ingredient in recipe.Ingredients)
        {
            var product = ingredient.ProductId is null ? null : await products.GetByIdAsync(ingredient.ProductId, ct);
            var profile = product?.NutritionProfile;
            if (product is null || profile is null || !profile.IsVerified || profile.EnergyKcal is null || profile.Protein is null || profile.Carbohydrates is null || profile.Fat is null)
            { missing.Add(ingredient.Id); continue; }
            decimal amount;
            var basis = ingredient.Unit == MeasurementUnit.Gram ? NutritionMeasurementBasis.Per100Grams : ingredient.Unit == MeasurementUnit.Milliliter ? NutritionMeasurementBasis.Per100Milliliters : (NutritionMeasurementBasis?)null;
            if (basis is not null)
            {
                if (basis != profile.MeasurementBasis) { missing.Add(ingredient.Id); continue; }
                amount = ingredient.Quantity;
            }
            else
            {
                var pack = product.Package;
                if (pack is null || pack.Unit == PackageMeasurementUnit.Each || pack.UnitsPerPackage <= 0 ||
                    (profile.MeasurementBasis == NutritionMeasurementBasis.Per100Grams && pack.Unit != PackageMeasurementUnit.Gram) ||
                    (profile.MeasurementBasis == NutritionMeasurementBasis.Per100Milliliters && pack.Unit != PackageMeasurementUnit.Milliliter))
                { missing.Add(ingredient.Id); continue; }
                if (pack is null ||
    pack.Unit == PackageMeasurementUnit.Each ||
    pack.UnitsPerPackage <= 0 ||
    pack.EdibleFraction is null ||
    (profile.MeasurementBasis == NutritionMeasurementBasis.Per100Grams &&
     pack.Unit != PackageMeasurementUnit.Gram) ||
    (profile.MeasurementBasis == NutritionMeasurementBasis.Per100Milliliters &&
     pack.Unit != PackageMeasurementUnit.Milliliter))
                {
                    missing.Add(ingredient.Id);
                    continue;
                }
                amount = ingredient.Quantity
    * pack.NetAmount
    / pack.UnitsPerPackage
    * pack.EdibleFraction.Value;
            }
            var ratio = amount / 100m;
            kcal += profile.EnergyKcal.Value * ratio; protein += profile.Protein.Value * ratio; carbs += profile.Carbohydrates.Value * ratio; fat += profile.Fat.Value * ratio;
        }
        var result = missing.Count == 0
            ? RecipeNutritionCalculation.Create(recipe.Id, recipe.Servings, true, "verified-profile-per-100-v1", kcal, protein, carbs, fat, [])
            : RecipeNutritionCalculation.Create(recipe.Id, recipe.Servings, false, "verified-profile-per-100-v1", null, null, null, null, missing);
        recipe.SetNutritionCalculation(result);
        return result;
    }
}
