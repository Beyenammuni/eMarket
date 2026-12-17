using eMarket.Domain.Businesses.ValueObjects;
using eMarket.Domain.Catalog.Products;

namespace eMarket.Application.Nutrition.Basket;

/// <summary>
/// Identifies food-sector products for basket nutrition features.
/// A nutrition profile is also required so non-food catalog items from
/// supermarkets (for example household goods) are not treated as food.
/// </summary>
public static class FoodBusinessTypePolicy
{
    public static bool IsFoodBusiness(BusinessType type)
    {
        ArgumentNullException.ThrowIfNull(type);

        return type == BusinessType.Grocery ||
               type == BusinessType.Supermarket ||
               type == BusinessType.Bakery ||
               type == BusinessType.Restaurant ||
               type == BusinessType.Butcher ||
               type == BusinessType.FishMarket ||
               type == BusinessType.FruitAndVegetable ||
               type == BusinessType.Cafe ||
               type == BusinessType.SweetsAndDesserts;
    }

    public static bool IsFoodProduct(Product product, BusinessType? businessType)
    {
        ArgumentNullException.ThrowIfNull(product);

        return businessType is not null &&
               IsFoodBusiness(businessType) &&
               product.NutritionProfile is not null;
    }
}
