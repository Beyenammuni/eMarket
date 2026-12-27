using eMarket.Application.AI.DecisionEngine;

namespace eMarket.UnitTests.AI;

public sealed class PazoraUnifiedDecisionEngineTests
{
    private readonly PazoraUnifiedDecisionEngine _engine = new();

    [Fact]
    public void Evaluate_AllocatesWithinBudgetAndUsesFefo()
    {
        var today = new DateOnly(2026, 12, 18);
        var productId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var early = Lot(productId, branchId, 2, 4m, today.AddDays(3));
        var late = Lot(productId, branchId, 5, 3m, today.AddDays(10));
        var result = _engine.Evaluate(Request(today, 18m, [new(productId, 5)], [late, early]));
        Assert.Equal(5, result.HouseholdBasket.Sum(x => x.Quantity));
        Assert.Equal(2, result.HouseholdBasket.Single(x => x.LotId == early.LotId).Quantity);
        Assert.Equal(3, result.HouseholdBasket.Single(x => x.LotId == late.LotId).Quantity);
        Assert.True(result.HouseholdBasketTotal <= 18m);
    }

    [Fact]
    public void Evaluate_ExcludesExpiredUnknownAndStorageUnverifiedLots()
    {
        var today = new DateOnly(2026, 12, 18);
        var productId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var expired = Lot(productId, branchId, 4, 1m, today.AddDays(-1));
        var unknown = Lot(productId, branchId, 4, 1m, today.AddDays(4)) with { SafetyStatus = InventorySafetyStatus.Unknown };
        var unverified = Lot(productId, branchId, 4, 1m, today.AddDays(4)) with { StorageConditionsVerified = false };
        var result = _engine.Evaluate(Request(today, 100m, [new(productId, 5)], [expired, unknown, unverified]));
        Assert.Empty(result.HouseholdBasket);
        Assert.Equal(5, result.HouseholdNeeds.Single().UnfulfilledUnits);
        Assert.NotEmpty(result.Warnings);
    }

    [Fact]
    public void Evaluate_ForecastsAndAllocatesOnlyVerifiedLocalProducerCapacity()
    {
        var today = new DateOnly(2026, 12, 18);
        var productId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var history = Enumerable.Range(1, 7).Select(offset => new DailyDemandObservation(productId, branchId, today.AddDays(-offset), 2)).ToArray();
        var local = new LocalProducerOffer(Guid.NewGuid(), productId, 20, 1.5m, "TRY", 2, true, true, [branchId]);
        var unverified = local with { ProducerId = Guid.NewGuid(), AvailableUnits = 100, IsVerified = false };
        var result = _engine.Evaluate(Request(today, 100m, [], [], history, [unverified, local]));
        var forecast = Assert.Single(result.DemandForecasts);
        Assert.Equal(28m, forecast.EstimatedUnits);
        Assert.Contains("accuracy not measured", forecast.Confidence);
        var procurement = Assert.Single(result.ProcurementNeeds);
        Assert.Equal(20, procurement.SuggestedProcurementUnits);
        Assert.Equal(8, procurement.UncoveredUnits);
        Assert.All(procurement.Allocations, x => Assert.True(x.IsLocal));
    }

    [Fact]
    public void Evaluate_AllocatesSupplierCapacityOnlyToCoveredBranches()
    {
        var today = new DateOnly(2026, 12, 18);
        var productId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var otherBranchId = Guid.NewGuid();
        var history = Enumerable.Range(1, 7)
            .Select(offset => new DailyDemandObservation(productId, branchId, today.AddDays(-offset), 2))
            .ToArray();
        var offer = new LocalProducerOffer(
            Guid.NewGuid(), productId, 100, 1m, "TRY", 2, true, true, [otherBranchId]);

        var result = _engine.Evaluate(Request(today, 100m, [], [], history, [offer]));
        var procurement = Assert.Single(result.ProcurementNeeds);

        Assert.Empty(procurement.Allocations);
        Assert.Equal(28, procurement.UncoveredUnits);
    }

    [Fact]
    public void Evaluate_DoesNotTreatMissingDatesAsConfirmedZeroDemand()
    {
        var today = new DateOnly(2026, 12, 18);
        var productId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var history = Enumerable.Range(1, 7)
            .Where(offset => offset != 4)
            .Select(offset => new DailyDemandObservation(productId, branchId, today.AddDays(-offset), 2))
            .ToArray();
        var offer = new LocalProducerOffer(Guid.NewGuid(), productId, 100, 1m, "TRY", 2, true, true, [branchId]);
        var result = _engine.Evaluate(Request(today, 100m, [], [], history, [offer]));
        var forecast = Assert.Single(result.DemandForecasts);
        Assert.False(forecast.IsObservationComplete);
        Assert.Equal(6, forecast.SampleDays);
        Assert.Contains("unknown, not zero", forecast.Confidence);
        var procurement = Assert.Single(result.ProcurementNeeds);
        Assert.Empty(procurement.Allocations);
        Assert.Equal(0, procurement.SuggestedProcurementUnits);
        Assert.Contains(result.Warnings, warning => warning.Contains("Missing dates are unknown", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Evaluate_RoundsProcurementToSupplierMinimumAndPackMultiple()
    {
        var today = new DateOnly(2026, 12, 18);
        var productId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var history = Enumerable.Range(1, 7)
            .Select(offset => new DailyDemandObservation(productId, branchId, today.AddDays(-offset), 1))
            .ToArray();
        var offer = new LocalProducerOffer(Guid.NewGuid(), productId, 50, 1m, "TRY", 2, true, true, [branchId],
            MinimumOrderQuantity: 5, OrderMultipleUnits: 4);

        var result = _engine.Evaluate(Request(today, 100m, [], [], history, [offer]));
        var procurement = Assert.Single(result.ProcurementNeeds);
        var allocation = Assert.Single(procurement.Allocations);

        Assert.Equal(14m, procurement.ForecastDemandUnits);
        Assert.Equal(16, allocation.Quantity);
        Assert.Equal(5, allocation.MinimumOrderQuantity);
        Assert.Equal(4, allocation.OrderMultipleUnits);
        Assert.Equal(16, procurement.SuggestedProcurementUnits);
        Assert.Equal(0, procurement.UncoveredUnits);
    }

    [Fact]
    public void Evaluate_SkipsSupplierOfferWhenMinimumCannotFitCapacityOrBudget()
    {
        var today = new DateOnly(2026, 12, 18);
        var productId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var history = Enumerable.Range(1, 7)
            .Select(offset => new DailyDemandObservation(productId, branchId, today.AddDays(-offset), 1))
            .ToArray();
        var offer = new LocalProducerOffer(Guid.NewGuid(), productId, 4, 1m, "TRY", 2, true, true, [branchId],
            MinimumOrderQuantity: 5);

        var result = _engine.Evaluate(Request(today, 100m, [], [], history, [offer]));
        var procurement = Assert.Single(result.ProcurementNeeds);

        Assert.Empty(procurement.Allocations);
        Assert.Equal(14, procurement.UncoveredUnits);
    }

    [Fact]
    public void Evaluate_SevenDayForecastMatchesLeadTimeDemandForTheSameHorizon()
    {
        var today = new DateOnly(2026, 12, 18);
        var productId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var history = Enumerable.Range(1, 7)
            .Select(offset => new DailyDemandObservation(productId, branchId, today.AddDays(-offset), 2))
            .ToArray();
        var offer = new LocalProducerOffer(Guid.NewGuid(), productId, 100, 1m, "TRY", 14, true, true, [branchId]);
        var engineResult = _engine.Evaluate(Request(today, 100m, [], [], history, [offer]));
        var forecast = Assert.Single(engineResult.DemandForecasts);
        var replenishmentSamples = Enumerable.Range(0, 28)
            .Select(offset => new ReplenishmentDemandSample(new DateOnly(2026, 11, 20).AddDays(offset), 2))
            .ToArray();
        var replenishment = MerchantReplenishmentCalculator.Calculate(
            replenishmentSamples, 95, 14, 0, 0, 100, averageDailyDemandOverride: 2m);
        Assert.Equal(28m, forecast.EstimatedUnits);
        Assert.Equal(28m, replenishment.LeadTimeDemand);
        Assert.Equal(forecast.EstimatedUnits, replenishment.LeadTimeDemand);
    }

    [Fact]
    public void Evaluate_ReportsNearExpiryAsReviewOnly()
    {
        var today = new DateOnly(2026, 12, 18);
        var productId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var lot = Lot(productId, branchId, 6, 2m, today.AddDays(2));
        var result = _engine.Evaluate(Request(today, 4m, [new(productId, 2)], [lot]));
        var review = Assert.Single(result.NearExpiryReviews);
        Assert.Equal(4, review.AvailableUnits);
        Assert.Contains("no automatic", review.Action);
        Assert.Equal(2, result.HouseholdBasket.Sum(x => x.Quantity));
    }

    [Fact]
    public void Evaluate_SubtractsHouseholdAllocationsBeforeRetailReplenishment()
    {
        var today = new DateOnly(2026, 12, 18);
        var productId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var lot = Lot(productId, branchId, 30, 1m, today.AddDays(20));
        var history = Enumerable.Range(1, 7)
            .Select(offset => new DailyDemandObservation(productId, branchId, today.AddDays(-offset), 2))
            .ToArray();

        var result = _engine.Evaluate(Request(today, 5m,
            [new HouseholdProductNeed(productId, 5)], [lot], history));

        var procurement = Assert.Single(result.ProcurementNeeds);
        Assert.Equal(25, procurement.EligibleStockUnits);
        Assert.Equal(3, procurement.UncoveredUnits);
    }

    [Fact]
    public void Evaluate_SubtractsAcceptedInboundPurchaseOrdersFromInventoryPosition()
    {
        var today = new DateOnly(2026, 12, 18);
        var productId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var history = Enumerable.Range(1, 7)
            .Select(offset => new DailyDemandObservation(productId, branchId, today.AddDays(-offset), 2))
            .ToArray();
        var inbound = new InboundPurchaseOrderSnapshot(productId, branchId, 10);

        var request = Request(today, 100m, [], [], history, []) with
        {
            InboundPurchaseOrders = [inbound]
        };
        var result = _engine.Evaluate(request);
        var procurement = Assert.Single(result.ProcurementNeeds);

        Assert.Equal(0, procurement.EligibleStockUnits);
        Assert.Equal(10, procurement.InboundUnits);
        Assert.Equal(10, procurement.InventoryPositionUnits);
        Assert.Equal(18, procurement.UncoveredUnits);
    }

    [Fact]
    public void Evaluate_RejectsInvalidInboundPurchaseOrderSnapshots()
    {
        var today = new DateOnly(2026, 12, 18);
        var invalid = new InboundPurchaseOrderSnapshot(Guid.NewGuid(), Guid.NewGuid(), 0);
        var request = Request(today, 100m, [], [], [], []) with
        {
            InboundPurchaseOrders = [invalid]
        };

        Assert.Throws<ArgumentException>(() => _engine.Evaluate(request));
    }

    [Fact]
    public void Evaluate_ExplicitZeroSalesDaysProduceLowEvidenceForecastAndWarning()
    {
        var today = new DateOnly(2026, 12, 18);
        var productId = Guid.NewGuid();
        var branchId = Guid.NewGuid();
        var noSales = Enumerable.Range(1, 7)
            .Select(offset => new DailyDemandObservation(productId, branchId, today.AddDays(-offset), 0))
            .ToArray();

        var result = _engine.Evaluate(Request(today, 50m, [], [], noSales, []));

        var forecast = Assert.Single(result.DemandForecasts);
        Assert.Equal(0m, forecast.EstimatedUnits);
        Assert.Equal(0, forecast.DaysWithSales);
        Assert.Contains("zero baseline", forecast.Confidence);
        Assert.Contains(result.Warnings,
            warning => warning.Contains("confirmed zero sales", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Warnings,
            warning => warning.Contains("no observed sales", StringComparison.OrdinalIgnoreCase));

        var procurement = Assert.Single(result.ProcurementNeeds);
        Assert.Equal(0, procurement.SuggestedProcurementUnits);
        Assert.Empty(procurement.Allocations);
    }

    [Fact]
    public void Evaluate_DoesNotInventForecastWithoutDemandHistory()
    {
        var today = new DateOnly(2026, 12, 18);
        var result = _engine.Evaluate(Request(today, 50m, [], [], [], []));
        Assert.Empty(result.DemandForecasts);
        Assert.Empty(result.ProcurementNeeds);
    }

    private static InventoryLotSnapshot Lot(Guid product, Guid branch, int quantity, decimal price, DateOnly expiry) =>
        new(Guid.NewGuid(), product, branch, "LOT-1", quantity, price, "TRY", expiry, true,
            InventorySafetyStatus.VerifiedSafe, new DateTime(2026, 12, 18, 8, 0, 0, DateTimeKind.Utc));

    private static UnifiedDecisionRequest Request(DateOnly today, decimal budget, IReadOnlyList<HouseholdProductNeed> needs,
        IReadOnlyList<InventoryLotSnapshot> lots, IReadOnlyList<DailyDemandObservation>? history = null,
        IReadOnlyList<LocalProducerOffer>? offers = null) =>
        new(today, new DateTime(2026, 12, 18, 9, 0, 0, DateTimeKind.Utc),
            new HouseholdPlanningProfile(budget, "TRY", 7, 0, needs), lots, history ?? [], offers ?? []);
}
