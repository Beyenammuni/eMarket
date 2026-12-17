using eMarket.Domain.Catalog.Products;

namespace eMarket.Application.Nutrition.Basket;

/// <summary>
/// Identifies food-sector products for basket nutrition features.
/// A nutrition profile is also required so non-food catalog items from
/// supermarkets (for example household goods) are not treated as food.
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

    public static bool IsFoodProduct(Product product, bool isFoodBusiness)
    {
        ArgumentNullException.ThrowIfNull(product);
        return isFoodBusiness && product.NutritionProfile is not null;
    }
}
