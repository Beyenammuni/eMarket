using eMarket.Application.Common.IRepositories;

namespace eMarket.Application.Nutrition.Basket.Queries.GetSmartBasket;

public enum SmartBasketStockStatus
{
    Available,
    Unavailable,
    InventoryNotReported
}

public sealed record SmartBasketFulfillmentRequirement(
    Guid ProductId,
    Guid? VariantId,
    int Quantity);

public sealed record SmartBasketBranchInventory(
    Guid BranchId,
    IReadOnlyCollection<ProductStockAvailability> Stock);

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

    public static (SmartBasketStockStatus Status, int EligibleBranchCount) EvaluateBusiness(
        IEnumerable<SmartBasketFulfillmentRequirement> requirements,
        IEnumerable<SmartBasketBranchInventory> branches)
    {
        ArgumentNullException.ThrowIfNull(requirements);
        ArgumentNullException.ThrowIfNull(branches);

        var required = requirements
            .GroupBy(item => (item.ProductId, item.VariantId))
            .Select(group => new SmartBasketFulfillmentRequirement(
                group.Key.ProductId,
                group.Key.VariantId,
                group.Sum(item => item.Quantity)))
            .ToArray();
        var branchSnapshots = branches.ToArray();

        if (required.Length == 0)
            return (SmartBasketStockStatus.Available, branchSnapshots.Length);

        if (branchSnapshots.Length == 0)
            return (SmartBasketStockStatus.Unavailable, 0);

        var eligibleBranchCount = branchSnapshots.Count(branch =>
            required.All(item =>
            {
                var matching = branch.Stock
                    .Where(stock =>
                        stock.ProductId == item.ProductId &&
                        stock.VariantId == item.VariantId)
                    .Sum(stock => stock.AvailableQuantity);

                return matching >= item.Quantity &&
                    branch.Stock.Any(stock =>
                        stock.ProductId == item.ProductId &&
                        stock.VariantId == item.VariantId);
            }));

        if (eligibleBranchCount > 0)
            return (SmartBasketStockStatus.Available, eligibleBranchCount);

        var anyReportedInventory = required.Any(item =>
            branchSnapshots.Any(branch => branch.Stock.Any(stock =>
                stock.ProductId == item.ProductId &&
                stock.VariantId == item.VariantId)));

        return (
            anyReportedInventory
                ? SmartBasketStockStatus.Unavailable
                : SmartBasketStockStatus.InventoryNotReported,
            0);
    }
}
