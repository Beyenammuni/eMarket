using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.Nutrition.Basket;

public sealed record NutritionBasketLine(Product Product, decimal CartQuantity);
public sealed record NutritionBasketNutrients(decimal EnergyKcal, decimal ProteinGrams, decimal CarbohydratesGrams, decimal SugarsGrams, decimal FatGrams, decimal SaturatedFatGrams, decimal FiberGrams, decimal SaltGrams);
public sealed record UncalculatedBasketItem(Guid ProductId, string ProductName, string Reason);
public sealed record NutritionBasketResult(NutritionBasketNutrients Totals, IReadOnlyList<UncalculatedBasketItem> UncalculatedItems, int CalculatedItemCount);

/// <summary>
/// Calculates basket totals only from verified nutrition profiles and package quantities
/// whose measurement units can be matched to the profile's per-100 basis.
/// </summary>
public sealed class NutritionBasketCalculator
{
    public NutritionBasketResult Calculate(IEnumerable<NutritionBasketLine> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);

        decimal energy = 0;
        decimal protein = 0;
        decimal carbs = 0;
        decimal sugars = 0;
        decimal fat = 0;
        decimal saturatedFat = 0;
        decimal fiber = 0;
        decimal salt = 0;

        var skipped = new List<UncalculatedBasketItem>();
        var calculated = 0;

        foreach (var line in lines)
        {
            var product = line.Product;
            var profile = product.NutritionProfile;
            var package = product.Package;
            string? reason = null;

            if (line.CartQuantity <= 0)
            {
                reason = "Cart quantity must be positive.";
            }
            else if (profile is null || !profile.IsVerified)
            {
                reason = "Verified nutrition data is unavailable.";
            }
            else if (package is null)
            {
                reason = "Package quantity is missing.";
            }
            else if (package.EdibleFraction is null)
            {
                reason = "Edible fraction is unknown.";
            }
            else if (package.Unit == PackageMeasurementUnit.Each)
            {
                reason = "Package contents are counted but not declared by mass or volume.";
            }
            else if (profile.MeasurementBasis == NutritionMeasurementBasis.Per100Grams &&
                     package.Unit != PackageMeasurementUnit.Gram)
            {
                reason = "Nutrition is per 100 g but package is not measured by mass.";
            }
            else if (profile.MeasurementBasis == NutritionMeasurementBasis.Per100Milliliters &&
                     package.Unit != PackageMeasurementUnit.Milliliter)
            {
                reason = "Nutrition is per 100 ml but package is not measured by volume.";
            }
            else if (profile.EnergyKcal is null ||
                     profile.Protein is null ||
                     profile.Carbohydrates is null ||
                     profile.Sugars is null ||
                     profile.Fat is null ||
                     profile.SaturatedFat is null ||
                     profile.Fiber is null ||
                     profile.Salt is null)
            {
                reason = "One or more nutrient values needed for complete totals are missing.";
            }

            if (reason is not null)
            {
                skipped.Add(new(product.Id.Value, product.Name.Value, reason));
                continue;
            }

            // CartQuantity is the number of sellable packages in the cart.
            // NetAmount is the mass/volume of one package; nutrition is expressed per 100 units.
            var consumedAmount = line.CartQuantity *
                                 package!.NetAmount *
                                 package.EdibleFraction!.Value;
            var nutritionMultiplier = consumedAmount / 100m;

            energy += profile!.EnergyKcal!.Value * nutritionMultiplier;
            protein += profile.Protein!.Value * nutritionMultiplier;
            carbs += profile.Carbohydrates!.Value * nutritionMultiplier;
            sugars += profile.Sugars!.Value * nutritionMultiplier;
            fat += profile.Fat!.Value * nutritionMultiplier;
            saturatedFat += profile.SaturatedFat!.Value * nutritionMultiplier;
            fiber += profile.Fiber!.Value * nutritionMultiplier;
            salt += profile.Salt!.Value * nutritionMultiplier;

            calculated++;
        }

        return new(
            new(energy, protein, carbs, sugars, fat, saturatedFat, fiber, salt),
            skipped,
            calculated);
    }
}
