using eMarket.Domain.Catalog.Products;

namespace eMarket.Application.Nutrition.Basket;

/// <summary>
/// Uses the seller's registered business type to identify food products.
/// General grocery/supermarket catalogs can contain non-food goods, so those
/// require a nutrition profile as an additional food signal. Dedicated food
/// sellers may have food products whose nutrition profile has not been entered
/// yet; those products remain visible as uncalculated items.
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

        if (!IsFoodBusiness(businessType))
        {
            return false;
        }

        // Grocers and supermarkets may also sell household, pharmacy or other
        // non-food items. A nutrition profile is the reliable discriminator.
        if (businessType is "Grocery" or "Supermarket")
        {
            return product.NutritionProfile is not null;
        }

        // Dedicated food businesses may list products before nutrition data
        // has been verified or entered.
        return true;
    }
}
