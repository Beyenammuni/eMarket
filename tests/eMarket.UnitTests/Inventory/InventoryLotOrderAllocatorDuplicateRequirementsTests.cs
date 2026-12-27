using eMarket.Application.Sales.Orders.Services;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Inventory.Entities;

namespace eMarket.UnitTests.Inventory;

public sealed class InventoryLotOrderAllocatorDuplicateRequirementsTests
{
    [Fact]
    public void HasRequiredStock_AggregatesDuplicateProductRequirementsBeforeCheckingAvailability()
    {
        var branchId = BranchId.New();
        var productId = ProductId.New();
        var inventory = BranchInventory.Create(branchId, productId, null, 5);
        InventoryStockRequirement[] requirements =
        [
            new(productId, null, 3),
            new(productId, null, 3)
        ];

        Assert.False(InventoryLotOrderAllocator.HasRequiredStock(
            branchId, requirements, [inventory], [], new DateOnly(2026, 12, 27)));
    }

    [Fact]
    public void HasRequiredStock_AllowsDuplicateProductRequirementsWhenCombinedStockIsSufficient()
    {
        var branchId = BranchId.New();
        var productId = ProductId.New();
        var inventory = BranchInventory.Create(branchId, productId, null, 6);
        InventoryStockRequirement[] requirements =
        [
            new(productId, null, 3),
            new(productId, null, 3)
        ];

        Assert.True(InventoryLotOrderAllocator.HasRequiredStock(
            branchId, requirements, [inventory], [], new DateOnly(2026, 12, 27)));
    }
}
