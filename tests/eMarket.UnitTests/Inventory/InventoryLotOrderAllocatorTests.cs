using eMarket.Application.Sales.Orders.Services;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Inventory.Entities;

namespace eMarket.UnitTests.Inventory;

public sealed class InventoryLotOrderAllocatorTests
{
    private static readonly DateOnly Today = new(2026, 12, 27);
    private static readonly DateTime NowUtc = new(2026, 12, 27, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void HasRequiredStock_UsesVerifiedEligibleLots()
    {
        var branchId = BranchId.New();
        var productId = ProductId.New();
        var inventory = BranchInventory.Create(branchId, productId, null, 8);
        var lot = CreateLot(branchId, productId, "LOT-001", 8, Today.AddDays(4));
        lot.VerifyStorage("Verified", NowUtc);

        Assert.True(InventoryLotOrderAllocator.HasRequiredStock(
            branchId, [new InventoryStockRequirement(productId, null, 6)],
            [inventory], [lot], Today));
    }

    [Fact]
    public void HasRequiredStock_DoesNotCountUnverifiedOrBlockedLots()
    {
        var branchId = BranchId.New();
        var productId = ProductId.New();
        var inventory = BranchInventory.Create(branchId, productId, null, 8);
        var unverified = CreateLot(branchId, productId, "LOT-UNVERIFIED", 4, Today.AddDays(5));
        var blocked = CreateLot(branchId, productId, "LOT-BLOCKED", 4, Today.AddDays(5));
        blocked.VerifyStorage("Verified", NowUtc);
        blocked.Block("Quality issue", NowUtc.AddMinutes(1));

        Assert.False(InventoryLotOrderAllocator.HasRequiredStock(
            branchId, [new InventoryStockRequirement(productId, null, 1)],
            [inventory], [unverified, blocked], Today));
    }

    [Fact]
    public void HasRequiredStock_DoesNotCountExpiredLots()
    {
        var branchId = BranchId.New();
        var productId = ProductId.New();
        var inventory = BranchInventory.Create(branchId, productId, null, 5);
        var lot = CreateLot(branchId, productId, "LOT-EXPIRED", 5, Today.AddDays(-1));
        lot.VerifyStorage("Verified", NowUtc);

        Assert.False(InventoryLotOrderAllocator.HasRequiredStock(
            branchId, [new InventoryStockRequirement(productId, null, 1)],
            [inventory], [lot], Today));
    }

    [Fact]
    public void HasRequiredStock_AllowsLegacyUntrackedStockAfterTrackedLots()
    {
        var branchId = BranchId.New();
        var productId = ProductId.New();
        var inventory = BranchInventory.Create(branchId, productId, null, 10);
        var trackedLot = CreateLot(branchId, productId, "LOT-TRACKED", 4, Today.AddDays(5));
        trackedLot.VerifyStorage("Verified", NowUtc);

        Assert.True(InventoryLotOrderAllocator.HasRequiredStock(
            branchId, [new InventoryStockRequirement(productId, null, 7)],
            [inventory], [trackedLot], Today));
    }

    [Fact]
    public void HasRequiredStock_RejectsWhenAggregateAvailableQuantityIsInsufficient()
    {
        var branchId = BranchId.New();
        var productId = ProductId.New();
        var inventory = BranchInventory.Create(branchId, productId, null, 3);

        Assert.False(InventoryLotOrderAllocator.HasRequiredStock(
            branchId, [new InventoryStockRequirement(productId, null, 4)],
            [inventory], [], Today));
    }

    private static InventoryLot CreateLot(
        BranchId branchId, ProductId productId, string lotCode, int quantity, DateOnly expiryDate) =>
        InventoryLot.Receive(branchId, productId, null, lotCode, NowUtc.AddDays(-2), expiryDate, quantity, "Ambient");
}
