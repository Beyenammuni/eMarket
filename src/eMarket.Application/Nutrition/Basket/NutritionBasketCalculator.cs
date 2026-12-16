using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.Nutrition.Basket;

public sealed record NutritionBasketLine(Product Product, decimal CartQuantity);
public sealed record NutritionBasketNutrients(decimal EnergyKcal, decimal ProteinGrams, decimal CarbohydratesGrams, decimal SugarsGrams, decimal FatGrams, decimal SaturatedFatGrams, decimal FiberGrams, decimal SaltGrams);
public sealed record UncalculatedBasketItem(Guid ProductId, string ProductName, string Reason);
public sealed record NutritionBasketResult(NutritionBasketNutrients Totals, IReadOnlyList<UncalculatedBasketItem> UncalculatedItems, int CalculatedItemCount);

/// <summary>Calculates only from verified nutrition profiles whose package basis is explicitly convertible.</summary>
public sealed class NutritionBasketCalculator
{
    public NutritionBasketResult Calculate(IEnumerable<NutritionBasketLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        decimal energy = 0, protein = 0, carbs = 0, sugars = 0, fat = 0, satFat = 0, fiber = 0, salt = 0;
        var skipped = new List<UncalculatedBasketItem>();
        var calculated = 0;
        foreach (var line in lines)
        {
            var product = line.Product;
            string? reason = null;
            var profile = product.NutritionProfile;
            var package = product.Package;
            if (line.CartQuantity <= 0) reason = "Cart quantity must be positive.";
            else if (profile is null || !profile.IsVerified) reason = "Verified nutrition data is unavailable.";
            else if (package is null) reason = "Package quantity is missing.";
            else if (package.EdibleFraction is null)
                reason = "Edible fraction is unknown.";
            else if (package.Unit == PackageMeasurementUnit.Each) reason = "Package contents are counted but not declared by mass or volume.";
            else if (profile.MeasurementBasis == NutritionMeasurementBasis.Per100Grams && package.Unit != PackageMeasurementUnit.Gram) reason = "Nutrition is per 100 g but package is not measured by mass.";
            else if (profile.MeasurementBasis == NutritionMeasurementBasis.Per100Milliliters && package.Unit != PackageMeasurementUnit.Milliliter) reason = "Nutrition is per 100 ml but package is not measured by volume.";
            else if (profile.EnergyKcal is null || profile.Protein is null || profile.Carbohydrates is null || profile.Sugars is null || profile.Fat is null || profile.SaturatedFat is null || profile.Fiber is null || profile.Salt is null) reason = "One or more nutrient values needed for complete totals are missing.";
            if (reason is not null)
            {
                skipped.Add(new(product.Id.Value, product.Name.Value, reason));
                continue;
            }
        }
        return new(new(energy, protein, carbs, sugars, fat, satFat, fiber, salt), skipped, calculated);
    }
}
