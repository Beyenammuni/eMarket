using eMarket.Domain.AI.Retail;

namespace eMarket.UnitTests.AI.Retail;

public sealed class MerchantRetailEvidenceEntityTests
{
    private static readonly Guid BusinessId = Guid.NewGuid();
    private static readonly Guid BranchId = Guid.NewGuid();
    private static readonly Guid ProductId = Guid.NewGuid();
    private static readonly DateOnly BusinessDate = new(2026, 12, 26);
    private static readonly DateTime UtcNow = new(2026, 12, 27, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void DailyCloseout_RequiresStableIdempotencyKeyAndUtcTimestamp()
    {
        var exception = Assert.Throws<ArgumentException>(() =>
            MerchantDailyCloseout.Create(
                BusinessId, BranchId, BusinessDate, "Europe/Istanbul",
                "Manual", " ", UtcNow));

        Assert.Contains("idempotency", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DailyCloseout_RejectsNonUtcTimestamp()
    {
        Assert.Throws<ArgumentException>(() =>
            MerchantDailyCloseout.Create(
                BusinessId, BranchId, BusinessDate, "Europe/Istanbul",
                "Manual", "closeout-2026-12-26", DateTime.SpecifyKind(UtcNow, DateTimeKind.Local)));
    }

    [Fact]
    public void ExplicitZeroSales_RequiresCompleteObservationAndCloseout()
    {
        Assert.Throws<ArgumentException>(() =>
            MerchantDailySalesObservation.Create(
                BusinessId, BranchId, ProductId, null, BusinessDate,
                0, 0, 0, 0m, 0m, 0m, "TRY",
                isComplete: true, isExplicitZeroSales: true,
                "Manual", "sales-zero-1", UtcNow));
    }

    [Fact]
    public void ExplicitZeroSales_AcceptsCompleteZeroObservationWithCloseout()
    {
        var closeoutId = Guid.NewGuid();

        var observation = MerchantDailySalesObservation.Create(
            BusinessId, BranchId, ProductId, null, BusinessDate,
            0, 0, 0, 0m, 0m, 0m, "TRY",
            isComplete: true, isExplicitZeroSales: true,
            "Manual", "sales-zero-2", UtcNow, closeoutId);

        Assert.True(observation.IsComplete);
        Assert.True(observation.IsExplicitZeroSales);
        Assert.Equal(0, observation.NetUnitMovement);
        Assert.Equal(closeoutId, observation.CloseoutId);
    }

    [Fact]
    public void ExplicitZeroSales_CanIncludeReturnsFromEarlierSales()
    {
        var observation = MerchantDailySalesObservation.Create(
            BusinessId, BranchId, ProductId, null, BusinessDate,
            0, 2, 0, 0m, -20m, 0m, "TRY",
            isComplete: true, isExplicitZeroSales: true,
            "PosImport", "zero-sales-with-return", UtcNow, Guid.NewGuid());

        Assert.True(observation.IsExplicitZeroSales);
        Assert.Equal(0, observation.UnitsSold);
        Assert.Equal(2, observation.ReturnedUnits);
        Assert.Equal(-2, observation.NetUnitMovement);
    }

    [Fact]
    public void IncompleteObservation_CannotBeMarkedAsExplicitZero()
    {
        Assert.Throws<ArgumentException>(() =>
            MerchantDailySalesObservation.Create(
                BusinessId, BranchId, ProductId, null, BusinessDate,
                0, 0, 0, 0m, 0m, 0m, "TRY",
                isComplete: false, isExplicitZeroSales: true,
                "CsvImport", "sales-zero-3", UtcNow, Guid.NewGuid()));
    }

    [Fact]
    public void CompleteSalesObservation_RequiresReconciledCloseoutReference()
    {
        Assert.Throws<ArgumentException>(() =>
            MerchantDailySalesObservation.Create(
                BusinessId, BranchId, ProductId, null, BusinessDate,
                3, 1, 0, 30m, 20m, 5m, "TRY",
                isComplete: true, isExplicitZeroSales: false,
                "PosImport", "sales-complete-without-closeout", UtcNow));
    }

    [Fact]
    public void SalesObservation_ExposesSameDayUnitMovementSeparately()
    {
        var observation = MerchantDailySalesObservation.Create(
            BusinessId, BranchId, ProductId, null, BusinessDate,
            8, 2, 1, 80m, 60m, 10m, "TRY",
            isComplete: false, isExplicitZeroSales: false,
            "PosImport", "sales-net-units", UtcNow);

        Assert.Equal(6, observation.NetUnitMovement);
        Assert.Equal(1, observation.CancelledUnits);
    }

    [Fact]
    public void DailyCloseout_RejectsUnknownTimeZone()
    {
        Assert.Throws<ArgumentException>(() =>
            MerchantDailyCloseout.Create(
                BusinessId, BranchId, BusinessDate, "Unknown/Invalid-Time-Zone",
                "Manual", "closeout-invalid-zone", UtcNow));
    }

    [Fact]
    public void SalesObservation_AllowsReturnsFromEarlierSalesAndNegativeNetRevenue()
    {
        var observation = MerchantDailySalesObservation.Create(
            BusinessId, BranchId, ProductId, null, BusinessDate,
            2, 5, 0, 20m, -10m, 0m, "TRY",
            isComplete: false, isExplicitZeroSales: false,
            "PosImport", "sales-return-from-prior-days", UtcNow);

        Assert.Equal(2, observation.UnitsSold);
        Assert.Equal(5, observation.ReturnedUnits);
        Assert.Equal(-3, observation.NetUnitMovement);
        Assert.Equal(-10m, observation.NetRevenue);
    }

    [Fact]
    public void AvailabilityObservation_RejectsInconsistentSellableQuantity()
    {
        Assert.Throws<ArgumentException>(() =>
            MerchantInventoryAvailabilityObservation.Create(
                BusinessId, BranchId, ProductId, null, UtcNow,
                onHandUnits: 10, reservedUnits: 3, unavailableUnits: 1, sellableUnits: 8,
                "PosImport", "availability-1"));
    }

    [Fact]
    public void AvailabilityObservation_IdentifiesObservedStockout()
    {
        var observation = MerchantInventoryAvailabilityObservation.Create(
            BusinessId, BranchId, ProductId, null, UtcNow,
            onHandUnits: 5, reservedUnits: 5, unavailableUnits: 0, sellableUnits: 0,
            "PosImport", "availability-2");

        Assert.True(observation.IsStockout);
    }

    [Fact]
    public void UnfulfilledDemand_RequiresUnavailableUnitsToReconcile()
    {
        Assert.Throws<ArgumentException>(() =>
            MerchantUnfulfilledDemandEvent.Create(
                BusinessId, BranchId, ProductId, null, UtcNow,
                requestedUnits: 8, fulfilledUnits: 5, unavailableUnits: 2,
                "OutOfStock", "PosImport", "failed-sale-1"));
    }

    [Fact]
    public void UnfulfilledDemand_PreservesObservedLostUnits()
    {
        var demand = MerchantUnfulfilledDemandEvent.Create(
            BusinessId, BranchId, ProductId, null, UtcNow,
            requestedUnits: 8, fulfilledUnits: 5, unavailableUnits: 3,
            "OutOfStock", "PosImport", "failed-sale-2");

        Assert.Equal(3, demand.UnavailableUnits);
        Assert.Equal(8, demand.RequestedUnits);
    }
}
