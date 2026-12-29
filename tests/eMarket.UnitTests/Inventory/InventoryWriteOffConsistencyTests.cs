using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Inventory.Entities;

namespace eMarket.UnitTests.Inventory;

public sealed class InventoryWriteOffConsistencyTests
{
    [Fact]
    public void WriteOff_ShouldReduceLotAndBranchAggregateBySameQuantity()
    {
        var now = new DateTime(2026, 12, 29, 10, 0, 0, DateTimeKind.Utc);
        var branchId = BranchId.New();
        var productId = ProductId.New();
        var lot = InventoryLot.Receive(branchId, productId, null,
            "WRITE-OFF-001", now, DateOnly.FromDateTime(now.AddDays(10)),
            10, "Ambient");
        var inventory = BranchInventory.Create(branchId, productId, null, 10);

        lot.RemoveAvailableQuantity(4, now.AddMinutes(1));
        inventory.DecreaseStock(4);

        Assert.Equal(6, lot.QuantityRemaining);
        Assert.Equal(6, inventory.Quantity);
        Assert.Equal(lot.QuantityRemaining, inventory.Quantity);
    }

    [Fact]
    public void WriteOff_ShouldNotConsumeReservedQuantity()
    {
        var now = new DateTime(2026, 12, 29, 10, 0, 0, DateTimeKind.Utc);
        var branchId = BranchId.New();
        var productId = ProductId.New();
        var lot = InventoryLot.Receive(branchId, productId, null,
            "WRITE-OFF-002", now, null, 10, null);
        var inventory = BranchInventory.Create(branchId, productId, null, 10);
        lot.VerifyStorage(null, now.AddMinutes(1));
        lot.Reserve(3, now.AddMinutes(2));
        inventory.ReserveStock(3);

        lot.RemoveAvailableQuantity(7, now.AddMinutes(3));
        inventory.DecreaseStock(7);

        Assert.Equal(3, lot.QuantityRemaining);
        Assert.Equal(3, lot.ReservedQuantity);
        Assert.Equal(3, inventory.Quantity);
        Assert.Equal(3, inventory.ReservedQuantity);
    }

    [Fact]
    public void WriteOff_ShouldRejectQuantityAboveAvailableStock()
    {
        var now = new DateTime(2026, 12, 29, 10, 0, 0, DateTimeKind.Utc);
        var branchId = BranchId.New();
        var productId = ProductId.New();
        var lot = InventoryLot.Receive(branchId, productId, null,
            "WRITE-OFF-003", now, null, 10, null);
        var inventory = BranchInventory.Create(branchId, productId, null, 10);
        lot.VerifyStorage(null, now.AddMinutes(1));
        lot.Reserve(4, now.AddMinutes(2));
        inventory.ReserveStock(4);

        Assert.Throws<InvalidOperationException>(() =>
            lot.RemoveAvailableQuantity(7, now.AddMinutes(3)));
        Assert.Throws<InvalidOperationException>(() => inventory.DecreaseStock(7));
        Assert.Equal(10, lot.QuantityRemaining);
        Assert.Equal(10, inventory.Quantity);
    }
}
