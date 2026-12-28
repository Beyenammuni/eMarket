using eMarket.Application.Common.IRepositories;

namespace eMarket.Application.Nutrition.Basket.Queries.GetSmartBasket;

public enum SmartBasketStockStatus
{
    Available,
    Unavailable,
    InventoryNotReported
}

public static class SmartBasketAvailabilityEvaluator
{
    public static SmartBasketStockStatus Evaluate(
        Guid productId,
        Guid? variantId,
        IEnumerable<ProductStockAvailability> inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);

        var matchingRecords = inventory
            .Where(item =>
                item.ProductId == productId &&
                item.VariantId == variantId)
            .ToArray();

        if (matchingRecords.Length == 0)
        {
            return SmartBasketStockStatus.InventoryNotReported;
        }

        return matchingRecords.Any(item => item.AvailableQuantity > 0)
            ? SmartBasketStockStatus.Available
            : SmartBasketStockStatus.Unavailable;
    }
}
