using eMarket.Domain.Catalog.Products;

namespace eMarket.Application.Nutrition.Basket;

/// <summary>
/// Uses the seller's registered business type as the food-sector boundary.
/// Grocery and supermarket sellers can have products without verified nutrition
/// data; those products are still food candidates and the calculator reports
/// them as uncalculated instead of silently hiding them. Non-food business types
/// such as Pharmacy, Cosmetics and Electronics are excluded.
/// </summary>
public static class FoodBusinessTypePolicy
{
    public static bool IsFoodBusiness(string? businessType)
    {
        return businessType is "Grocery" or
            "Supermarket" or
            "Bakery" or
            "Restaurant" or
            "Butcher" or
            "FishMarket" or
            "FruitAndVegetable" or
            "Cafe" or
            "SweetsAndDesserts";
    }

    public static bool IsFoodProduct(Product product, string? businessType)
    {
        ArgumentNullException.ThrowIfNull(product);
        return IsFoodBusiness(businessType);
    }
}
