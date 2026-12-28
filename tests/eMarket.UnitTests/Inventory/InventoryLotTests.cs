using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Inventory.Entities;

namespace eMarket.UnitTests.Inventory;

public sealed class InventoryLotTests
{
    [Fact]
    public void Receive_CreatesUnverifiedLot_AndDoesNotMakeItEligible()
    {
        var receivedAt = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
        var lot = InventoryLot.Receive(BranchId.New(), ProductId.New(), null,
            "LOT-2026-001", receivedAt, new DateOnly(2026, 12, 25), 12, "Keep refrigerated");

        Assert.Equal(12, lot.QuantityRemaining);
        Assert.Equal(12, lot.AvailableQuantity);
        Assert.Null(lot.StorageVerifiedAtUtc);
        Assert.False(lot.IsEligibleForRecommendation(new DateOnly(2026, 12, 18), 0));
    }

    [Fact]
    public void VerifyStorage_MakesUnblockedUnexpiredLotEligible()
    {
        var today = new DateOnly(2026, 12, 18);
        var receivedAt = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
        var lot = InventoryLot.Receive(BranchId.New(), ProductId.New(), null,
            "LOT-2026-002", receivedAt, today.AddDays(5), 8, "Keep refrigerated");

        lot.VerifyStorage("Temperature checked at receipt", receivedAt.AddMinutes(5));

        Assert.True(lot.IsEligibleForRecommendation(today, 2));
        Assert.False(lot.IsEligibleForRecommendation(today, 6));
    }

    [Fact]
    public void Block_RemovesStorageVerificationAndPreventsReservation()
    {
        var now = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
        var lot = InventoryLot.Receive(BranchId.New(), ProductId.New(), null,
            "LOT-2026-003", now, nowDate().AddDays(5), 5, null);
        lot.VerifyStorage("Checked", now.AddMinutes(1));

        lot.Block("Temperature excursion", now.AddMinutes(2));

        Assert.True(lot.IsBlocked);
        Assert.Null(lot.StorageVerifiedAtUtc);
        Assert.Throws<InvalidOperationException>(() => lot.Reserve(1, now.AddMinutes(3)));
    }

    [Fact]
    public void ReservationAndFulfillment_CannotExceedRemainingQuantity()
    {
        var now = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
        var lot = InventoryLot.Receive(BranchId.New(), ProductId.New(), null,
            "LOT-2026-004", now, nowDate().AddDays(10), 5, null);
        lot.VerifyStorage("Checked", now);

        lot.Reserve(3, now.AddMinutes(1));
        Assert.Equal(2, lot.AvailableQuantity);
        Assert.Throws<InvalidOperationException>(() => lot.Reserve(3, now.AddMinutes(2)));

        lot.FulfillReservation(2, now.AddMinutes(3));
        lot.ReleaseReservation(1, now.AddMinutes(4));
        Assert.Equal(3, lot.QuantityRemaining);
        Assert.Equal(0, lot.ReservedQuantity);
        Assert.Equal(3, lot.AvailableQuantity);
    }

    [Fact]
    public void ConsumeForOrder_UsesOnlyVerifiedEligibleStock_AndCanBeRestored()
    {
        var today = new DateOnly(2026, 12, 18);
        var now = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
        var lot = InventoryLot.Receive(BranchId.New(), ProductId.New(), null,
            "LOT-2026-005", now, today.AddDays(5), 5, "Keep refrigerated");
        lot.VerifyStorage("Temperature verified", now.AddMinutes(1));

        lot.ConsumeForOrder(3, today, now.AddMinutes(2));

        Assert.Equal(2, lot.QuantityRemaining);
        Assert.Equal(2, lot.AvailableQuantity);
        Assert.Throws<InvalidOperationException>(() =>
            lot.ConsumeForOrder(3, today, now.AddMinutes(3)));

        lot.RestoreConsumedQuantity(3, now.AddMinutes(4));

        Assert.Equal(5, lot.QuantityRemaining);
        Assert.Throws<InvalidOperationException>(() =>
            lot.RestoreConsumedQuantity(1, now.AddMinutes(5)));
    }

    [Fact]
    public void Receive_RejectsExpiryBeforeReceiptAndInvalidQuantities()
    {
        var now = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
        Assert.Throws<ArgumentException>(() => InventoryLot.Receive(
            BranchId.New(), ProductId.New(), null, "LOT-X", now,
            nowDate().AddDays(-1), 1, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => InventoryLot.Receive(
            BranchId.New(), ProductId.New(), null, "LOT-X", now,
            null, 0, null));
    }


    [Fact]
    public void Receive_PreservesLotSpecificPurchaseCostAndNormalizesCurrency()
    {
        var now = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);

        var lot = InventoryLot.Receive(
            BranchId.New(), ProductId.New(), null,
            "LOT-COST-001", now, DateOnly.FromDateTime(now).AddDays(10), 4, "Refrigerated",
            25.50m, "try");

        Assert.Equal(25.50m, lot.UnitCost);
        Assert.Equal("TRY", lot.CostCurrency);
    }

    [Fact]
    public void Receive_RejectsIncompleteOrNegativeLotCost()
    {
        var now = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);

        Assert.Throws<ArgumentException>(() => InventoryLot.Receive(
            BranchId.New(), ProductId.New(), null, "LOT-COST-002", now,
            null, 1, null, 25m, null));
        Assert.Throws<ArgumentException>(() => InventoryLot.Receive(
            BranchId.New(), ProductId.New(), null, "LOT-COST-003", now,
            null, 1, null, null, "TRY"));
        Assert.Throws<ArgumentOutOfRangeException>(() => InventoryLot.Receive(
            BranchId.New(), ProductId.New(), null, "LOT-COST-004", now,
            null, 1, null, -1m, "TRY"));
    }

    [Fact]
    public void ManualStockRemoval_UpdatesLotAvailabilityWithoutTouchingReservedUnits()
    {
        var now = new DateTime(2026, 12, 18, 10, 0, 0, DateTimeKind.Utc);
        var lot = InventoryLot.Receive(
            BranchId.New(), ProductId.New(), null,
            "LOT-ADJUSTMENT-001", now, nowDate().AddDays(10), 8, "Ambient");
        lot.VerifyStorage("Stock count checked", now.AddMinutes(1));
        lot.Reserve(3, now.AddMinutes(2));

        lot.RemoveAvailableQuantity(5, now.AddMinutes(3));

        Assert.Equal(3, lot.QuantityRemaining);
        Assert.Equal(3, lot.ReservedQuantity);
        Assert.Equal(0, lot.AvailableQuantity);
        Assert.Throws<InvalidOperationException>(() =>
            lot.RemoveAvailableQuantity(1, now.AddMinutes(4)));
    }

    private static DateOnly nowDate() => new(2026, 12, 18);
}
