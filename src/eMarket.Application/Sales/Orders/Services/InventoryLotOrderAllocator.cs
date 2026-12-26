using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Sales.Orders;

namespace eMarket.Application.Sales.Orders.Services;

public sealed record InventoryStockRequirement(
    eMarket.Domain.Catalog.Products.ProductId ProductId,
    Guid? VariantId,
    int Quantity);

/// <summary>
/// Uses verified, unblocked, in-date lots first (FEFO). Aggregate stock not represented by any lot
/// remains legacy stock and can be used only after all tracked lot quantities are accounted for.
/// </summary>
public static class InventoryLotOrderAllocator
{
    public static bool HasRequiredStock(
        BranchId branchId,
        IReadOnlyCollection<InventoryStockRequirement> requirements,
        IReadOnlyCollection<BranchInventory> inventories,
        IReadOnlyCollection<InventoryLot> lots,
        DateOnly asOfDate)
    {
        foreach (var requirement in AggregateRequirements(requirements))
        {
            var inventory = inventories.FirstOrDefault(x =>
                x.BranchId == branchId &&
                x.ProductId == requirement.ProductId &&
                x.VariantId == requirement.VariantId);
            if (inventory is null || inventory.AvailableQuantity < requirement.Quantity)
                return false;

            var matchingLots = lots.Where(x =>
                x.BranchId == branchId &&
                x.ProductId == requirement.ProductId &&
                x.VariantId == requirement.VariantId).ToArray();
            var trackedAvailable = matchingLots.Sum(x => x.AvailableQuantity);
            var legacyAvailable = Math.Max(0, inventory.AvailableQuantity - trackedAvailable);
            var eligibleLotAvailable = matchingLots
                .Where(x => x.IsEligibleForRecommendation(asOfDate, 0))
                .Sum(x => x.AvailableQuantity);

            if (eligibleLotAvailable + legacyAvailable < requirement.Quantity)
                return false;
        }

        return true;
    }

    private static IReadOnlyCollection<InventoryStockRequirement> AggregateRequirements(
        IReadOnlyCollection<InventoryStockRequirement> requirements) =>
        requirements
            .GroupBy(x => (x.ProductId, x.VariantId))
            .Select(group => new InventoryStockRequirement(
                group.Key.ProductId,
                group.Key.VariantId,
                group.Sum(x => x.Quantity)))
            .ToArray();

    public static bool Allocate(
        Order order,
        BranchId branchId,
        IReadOnlyCollection<InventoryStockRequirement> requirements,
        IReadOnlyCollection<BranchInventory> inventories,
        IReadOnlyCollection<InventoryLot> lots,
        IBusinessDbContext db,
        DateOnly asOfDate,
        DateTime allocatedAtUtc)
    {
        if (!HasRequiredStock(branchId, requirements, inventories, lots, asOfDate))
            return false;

        foreach (var requirement in AggregateRequirements(requirements))
        {
            var inventory = inventories.FirstOrDefault(x =>
                x.BranchId == branchId &&
                x.ProductId == requirement.ProductId &&
                x.VariantId == requirement.VariantId);
            if (inventory is null || inventory.AvailableQuantity < requirement.Quantity)
                return false;

            var matchingLots = lots.Where(x =>
                    x.BranchId == branchId &&
                    x.ProductId == requirement.ProductId &&
                    x.VariantId == requirement.VariantId)
                .ToArray();
            var trackedAvailable = matchingLots.Sum(x => x.AvailableQuantity);
            var legacyAvailable = Math.Max(0, inventory.AvailableQuantity - trackedAvailable);
            var remaining = requirement.Quantity;

            foreach (var lot in matchingLots
                .Where(x => x.IsEligibleForRecommendation(asOfDate, 0))
                .OrderBy(x => x.ExpiryDate ?? DateOnly.MaxValue)
                .ThenBy(x => x.ReceivedAtUtc)
                .ThenBy(x => x.Id))
            {
                if (remaining == 0)
                    break;
                var quantity = Math.Min(remaining, lot.AvailableQuantity);
                if (quantity <= 0)
                    continue;

                lot.ConsumeForOrder(quantity, asOfDate, allocatedAtUtc);
                db.OrderLotAllocations.Add(OrderLotAllocation.Create(
                    order.Id, lot, quantity, allocatedAtUtc));
                remaining -= quantity;
            }

            if (remaining > legacyAvailable)
                return false;
        }

        return true;
    }
}
