using System;
using System.Collections.Generic;
using System.Linq;

namespace eMarket.Application.AI.DecisionEngine;

public enum InventorySafetyStatus { Unknown = 0, VerifiedSafe = 1, Unsafe = 2 }

public sealed record HouseholdProductNeed(Guid ProductId, int RequiredUnits, int Priority = 0);
public sealed record HouseholdPlanningProfile(decimal Budget, string Currency, int PlanningDays, int MinimumRemainingShelfLifeDays, IReadOnlyList<HouseholdProductNeed> Needs);
public sealed record InventoryLotSnapshot(Guid LotId, Guid ProductId, Guid BranchId, string LotCode, int AvailableUnits, decimal UnitPrice, string Currency, DateOnly? ExpiryDate, bool StorageConditionsVerified, InventorySafetyStatus SafetyStatus, DateTime LastUpdatedUtc);
public sealed record DailyDemandObservation(Guid ProductId, Guid BranchId, DateOnly Date, int UnitsSold);
public sealed record InboundPurchaseOrderSnapshot(Guid ProductId, Guid BranchId, int OutstandingUnits);
public sealed record LocalProducerOffer(Guid ProducerId, Guid ProductId, int AvailableUnits, decimal UnitPrice, string Currency, int LeadTimeDays, bool IsLocal, bool IsVerified, IReadOnlyList<Guid> ServiceableBranchIds, int? MinimumOrderQuantity = null, int? OrderMultipleUnits = null);
public sealed record UnifiedDecisionRequest(DateOnly AsOfDate, DateTime AsOfUtc, HouseholdPlanningProfile Household, IReadOnlyList<InventoryLotSnapshot> InventoryLots, IReadOnlyList<DailyDemandObservation> DemandHistory, IReadOnlyList<LocalProducerOffer> ProducerOffers, int RetailPlanningHorizonDays = 14, int NearExpiryWindowDays = 7, decimal? ProcurementBudget = null, bool PreferLocalProducers = true, IReadOnlyList<InboundPurchaseOrderSnapshot>? InboundPurchaseOrders = null);
public sealed record HouseholdBasketAllocation(Guid ProductId, Guid LotId, Guid BranchId, string LotCode, int Quantity, decimal UnitPrice, decimal LineTotal, DateOnly? ExpiryDate);
public sealed record HouseholdNeedResult(Guid ProductId, int RequestedUnits, int AllocatedUnits, int UnfulfilledUnits);
public sealed record DemandForecastResult(Guid ProductId, Guid BranchId, decimal EstimatedUnits, int SampleDays, int DaysWithSales, string Confidence, string Method, bool IsObservationComplete = true);
public sealed record NearExpiryLotReview(Guid LotId, Guid ProductId, Guid BranchId, string LotCode, int AvailableUnits, DateOnly ExpiryDate, int DaysUntilExpiry, string Action);
public sealed record ProducerProcurementAllocation(Guid ProductId, Guid ProducerId, int Quantity, decimal UnitPrice, decimal LineTotal, int LeadTimeDays, bool IsLocal, int? MinimumOrderQuantity = null, int? OrderMultipleUnits = null);
public sealed record ProcurementNeedResult(Guid ProductId, decimal ForecastDemandUnits, int EligibleStockUnits, int InboundUnits, int InventoryPositionUnits, int SuggestedProcurementUnits, int UncoveredUnits, IReadOnlyList<ProducerProcurementAllocation> Allocations);
public sealed record UnifiedDecisionResult(decimal HouseholdBudget, decimal HouseholdBasketTotal, decimal RemainingHouseholdBudget, string Currency, IReadOnlyList<HouseholdBasketAllocation> HouseholdBasket, IReadOnlyList<HouseholdNeedResult> HouseholdNeeds, IReadOnlyList<NearExpiryLotReview> NearExpiryReviews, IReadOnlyList<DemandForecastResult> DemandForecasts, IReadOnlyList<ProcurementNeedResult> ProcurementNeeds, IReadOnlyList<string> Warnings);

/// <summary>Deterministic decision-support baseline joining household demand, lot inventory/expiry, observed sales and verified producer capacity. No orders or stock mutations are performed.</summary>
public sealed class PazoraUnifiedDecisionEngine
{
    private const int ForecastSampleDays = 7;

    public UnifiedDecisionResult Evaluate(UnifiedDecisionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Household);
        ArgumentNullException.ThrowIfNull(request.InventoryLots);
        ArgumentNullException.ThrowIfNull(request.DemandHistory);
        ArgumentNullException.ThrowIfNull(request.ProducerOffers);
        ArgumentNullException.ThrowIfNull(request.Household.Needs);
        Validate(request);

        var currency = request.Household.Currency.Trim().ToUpperInvariant();
        var warnings = new List<string>();
        var eligibleLots = request.InventoryLots
            .Where(x => x.Currency.Equals(currency, StringComparison.OrdinalIgnoreCase))
            .Where(x => x.AvailableUnits > 0 && x.UnitPrice > 0)
            .Where(x => x.SafetyStatus == InventorySafetyStatus.VerifiedSafe && x.StorageConditionsVerified)
            .Where(x => !x.ExpiryDate.HasValue || x.ExpiryDate.Value >= request.AsOfDate.AddDays(request.Household.MinimumRemainingShelfLifeDays))
            .ToList();

        if (request.InventoryLots.Any(x => x.SafetyStatus == InventorySafetyStatus.Unknown))
            warnings.Add("Some inventory lots have unknown safety status and were excluded.");
        if (request.InventoryLots.Any(x => x.SafetyStatus == InventorySafetyStatus.Unsafe))
            warnings.Add("Lots marked unsafe were excluded.");
        if (request.InventoryLots.Any(x => !x.StorageConditionsVerified))
            warnings.Add("Lots with unverified required storage conditions were excluded.");
        if (request.InventoryLots.Any(x => x.ExpiryDate.HasValue && x.ExpiryDate.Value < request.AsOfDate))
            warnings.Add("Expired lots were excluded from household allocation and procurement stock.");

        var remainingByLot = eligibleLots.ToDictionary(x => x.LotId, x => x.AvailableUnits);
        var remainingBudget = request.Household.Budget;
        var basket = new List<HouseholdBasketAllocation>();
        var needResults = new List<HouseholdNeedResult>();

        foreach (var need in request.Household.Needs.OrderByDescending(x => x.Priority).ThenBy(x => x.ProductId))
        {
            var allocated = 0;
            var lots = eligibleLots.Where(x => x.ProductId == need.ProductId)
                .OrderBy(x => x.ExpiryDate ?? DateOnly.MaxValue)
                .ThenBy(x => x.UnitPrice).ThenBy(x => x.BranchId).ThenBy(x => x.LotId);
            foreach (var lot in lots)
            {
                if (allocated >= need.RequiredUnits || remainingBudget < lot.UnitPrice) break;
                var available = remainingByLot[lot.LotId];
                var affordable = GetAffordableUnits(remainingBudget, lot.UnitPrice);
                var quantity = Math.Min(need.RequiredUnits - allocated, Math.Min(available, affordable));
                if (quantity <= 0) continue;
                var lineTotal = decimal.Round(quantity * lot.UnitPrice, 2);
                basket.Add(new HouseholdBasketAllocation(lot.ProductId, lot.LotId, lot.BranchId, lot.LotCode, quantity, lot.UnitPrice, lineTotal, lot.ExpiryDate));
                remainingByLot[lot.LotId] -= quantity;
                remainingBudget = decimal.Round(remainingBudget - lineTotal, 2);
                allocated += quantity;
            }
            needResults.Add(new HouseholdNeedResult(need.ProductId, need.RequiredUnits, allocated, need.RequiredUnits - allocated));
        }

        var nearExpiry = eligibleLots.Where(x => x.ExpiryDate.HasValue && x.ExpiryDate.Value <= request.AsOfDate.AddDays(request.NearExpiryWindowDays))
            .Select(x => new NearExpiryLotReview(x.LotId, x.ProductId, x.BranchId, x.LotCode, remainingByLot[x.LotId], x.ExpiryDate!.Value,
                x.ExpiryDate.Value.DayNumber - request.AsOfDate.DayNumber,
                "Review sell-through, storage status and lawful handling; no automatic markdown or donation."))
            .Where(x => x.AvailableUnits > 0).OrderBy(x => x.ExpiryDate).ThenBy(x => x.ProductId).ToArray();

        var forecasts = BuildForecasts(request);
        var procurement = BuildProcurement(request, eligibleLots, remainingByLot, forecasts, currency, warnings);
        var basketTotal = decimal.Round(basket.Sum(x => x.LineTotal), 2);

        return new UnifiedDecisionResult(request.Household.Budget, basketTotal,
            decimal.Round(request.Household.Budget - basketTotal, 2), currency,
            basket, needResults, nearExpiry, forecasts, procurement, warnings);
    }

    private static IReadOnlyList<DemandForecastResult> BuildForecasts(UnifiedDecisionRequest request)
    {
        var firstDay = request.AsOfDate.AddDays(-ForecastSampleDays);
        var keys = request.DemandHistory.Select(x => (x.ProductId, x.BranchId)).Distinct()
            .OrderBy(x => x.ProductId).ThenBy(x => x.BranchId);
        var results = new List<DemandForecastResult>();
        foreach (var key in keys)
        {
            var observations = request.DemandHistory.Where(x => x.ProductId == key.ProductId && x.BranchId == key.BranchId && x.Date >= firstDay && x.Date < request.AsOfDate)
                .GroupBy(x => x.Date).ToDictionary(x => x.Key, x => x.Sum(v => v.UnitsSold));
            var daily = Enumerable.Range(0, ForecastSampleDays)
                .Select(offset => observations.TryGetValue(firstDay.AddDays(offset), out var units)
                    ? (int?)units
                    : null)
                .ToArray();
            var observedDays = daily.Count(x => x.HasValue);
            var completeObservations = observedDays == ForecastSampleDays;
            var daysWithSales = daily.Count(x => x.GetValueOrDefault() > 0);
            var averageDailyUnits = completeObservations
                ? daily.Sum(x => (decimal)x!.Value) / ForecastSampleDays
                : 0m;
            var estimate = completeObservations
                ? decimal.Round(averageDailyUnits * request.RetailPlanningHorizonDays, 1)
                : 0m;
            var confidence = !completeObservations
                ? $"Incomplete daily observations ({observedDays}/{ForecastSampleDays}); missing dates are unknown, not zero demand; procurement withheld"
                : daysWithSales >= 6
                    ? "Moderate historical coverage; accuracy not measured"
                    : daysWithSales > 0
                        ? "Low historical coverage; accuracy not measured"
                        : "Confirmed zero sales in complete sample; zero baseline is not evidence of zero future demand";
            results.Add(new DemandForecastResult(key.ProductId, key.BranchId, estimate, observedDays, daysWithSales,
                confidence, "7-calendar-day mean daily sales × retail planning horizon", completeObservations));
        }
        return results;
    }

    private static IReadOnlyList<ProcurementNeedResult> BuildProcurement(UnifiedDecisionRequest request, IReadOnlyList<InventoryLotSnapshot> eligibleLots,
        IReadOnlyDictionary<Guid, int> remainingByLot, IReadOnlyList<DemandForecastResult> forecasts, string currency, ICollection<string> warnings)
    {
        var output = new List<ProcurementNeedResult>();
        var procurementBudget = request.ProcurementBudget ?? decimal.MaxValue;
        var inboundByKey = (request.InboundPurchaseOrders ?? [])
            .GroupBy(x => (x.ProductId, x.BranchId))
            .ToDictionary(x => x.Key, x => x.Sum(row => row.OutstandingUnits));
        var remainingProducerCapacity = request.ProducerOffers.ToDictionary(
            x => (x.ProducerId, x.ProductId), x => x.AvailableUnits);
        foreach (var forecast in forecasts)
        {
            var stock = eligibleLots.Where(x => x.ProductId == forecast.ProductId && x.BranchId == forecast.BranchId).Sum(x => remainingByLot[x.LotId]);
            var target = (int)decimal.Ceiling(forecast.EstimatedUnits);
            var inbound = inboundByKey.GetValueOrDefault((forecast.ProductId, forecast.BranchId));
            var inventoryPosition = checked(stock + inbound);
            var shortage = Math.Max(0, target - inventoryPosition);
            var remaining = shortage;
            var allocations = new List<ProducerProcurementAllocation>();

            if (!forecast.IsObservationComplete || forecast.DaysWithSales == 0)
            {
                warnings.Add(!forecast.IsObservationComplete
                    ? $"Product {forecast.ProductId} has incomplete daily demand observations ({forecast.SampleDays}/{ForecastSampleDays}). Missing dates are unknown, not zero; automatic procurement was withheld."
                    : $"Product {forecast.ProductId} has confirmed zero sales in the complete 7-day sample. Automatic procurement was withheld pending sufficient demand data.");
            if (forecast.DaysWithSales == 0)
            {
                warnings.Add(
                    $"Product {forecast.ProductId} has no observed sales in the 7-day sample. Automatic procurement was withheld pending sufficient demand data.");

                output.Add(new ProcurementNeedResult(
                    forecast.ProductId,
                    forecast.EstimatedUnits,
                    stock,
                    inbound,
                    inventoryPosition,
                    0,
                    shortage,
                    allocations));

                continue;
            }
            var offers = request.ProducerOffers.Where(x => x.ProductId == forecast.ProductId &&
                    x.ServiceableBranchIds.Contains(forecast.BranchId) &&
                    x.Currency.Equals(currency, StringComparison.OrdinalIgnoreCase) && x.IsVerified &&
                    x.AvailableUnits > 0 && x.UnitPrice > 0 && x.LeadTimeDays <= request.RetailPlanningHorizonDays)
                .OrderBy(x => request.PreferLocalProducers && x.IsLocal ? 0 : 1)
                .ThenBy(x => x.UnitPrice).ThenBy(x => x.LeadTimeDays).ThenBy(x => x.ProducerId)
                .ToArray();
            if (offers.Length == 0 && request.ProducerOffers.Any(x => x.ProductId == forecast.ProductId))
                warnings.Add($"No verified supplier offer explicitly covers branch {forecast.BranchId} for product {forecast.ProductId}.");
            foreach (var offer in offers)
            {
                if (remaining == 0 || procurementBudget < offer.UnitPrice) break;
                var affordable = GetAffordableUnits(procurementBudget, offer.UnitPrice);
                var capacity = remainingProducerCapacity[(offer.ProducerId, offer.ProductId)];
                var quantity = Math.Min(remaining, Math.Min(capacity, affordable));
                if (quantity <= 0) continue;
                quantity = Math.Max(quantity, offer.MinimumOrderQuantity ?? 1);
                if (offer.OrderMultipleUnits is int multiple)
                {
                    var rounded = ((long)quantity + multiple - 1) / multiple * multiple;
                    if (rounded > int.MaxValue) continue;
                    quantity = (int)rounded;
                }
                if (quantity > capacity || quantity > affordable) continue;
                var lineTotal = decimal.Round(quantity * offer.UnitPrice, 2);
                allocations.Add(new ProducerProcurementAllocation(forecast.ProductId, offer.ProducerId, quantity, offer.UnitPrice, lineTotal, offer.LeadTimeDays, offer.IsLocal, offer.MinimumOrderQuantity, offer.OrderMultipleUnits));
                procurementBudget = decimal.Round(procurementBudget - lineTotal, 2);
                remainingProducerCapacity[(offer.ProducerId, offer.ProductId)] -= quantity;
                remaining = Math.Max(0, remaining - quantity);
            }
            if (forecast.DaysWithSales is > 0 and < 6)
            {
                warnings.Add(
                    $"Product {forecast.ProductId} has sales on only {forecast.DaysWithSales} of 7 days. Procurement is based on low-coverage demand and requires merchant review.");
            }
            if (remaining > 0)
                warnings.Add($"Product {forecast.ProductId} has an uncovered replenishment quantity of {remaining} units.");
            output.Add(new ProcurementNeedResult(forecast.ProductId, forecast.EstimatedUnits, stock, inbound,
                inventoryPosition, allocations.Sum(x => x.Quantity), remaining, allocations));
        }
        return output;
    }

    private static int GetAffordableUnits(decimal budget, decimal unitPrice)
    {
        var affordable = decimal.Floor(budget / unitPrice);
        return affordable >= int.MaxValue ? int.MaxValue : (int)affordable;
    }

    private static void Validate(UnifiedDecisionRequest request)
    {
        if (request.AsOfUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("AsOfUtc must be UTC.", nameof(request));
        if (request.Household.Budget <= 0 || string.IsNullOrWhiteSpace(request.Household.Currency) ||
            request.Household.PlanningDays <= 0 || request.Household.MinimumRemainingShelfLifeDays < 0)
            throw new ArgumentException("Household budget, currency and planning settings are invalid.");
        if (request.RetailPlanningHorizonDays <= 0 || request.NearExpiryWindowDays < 0)
            throw new ArgumentException("Retail planning windows are invalid.");
        if (request.ProcurementBudget is <= 0) throw new ArgumentException("Procurement budget must be positive when supplied.");
        if (request.Household.Needs.Any(x => x.ProductId == Guid.Empty || x.RequiredUnits <= 0))
            throw new ArgumentException("Household needs must contain valid product IDs and positive quantities.");
        if (request.InventoryLots.Any(x => x.LotId == Guid.Empty || x.ProductId == Guid.Empty || x.BranchId == Guid.Empty ||
            x.AvailableUnits < 0 || x.UnitPrice < 0 || x.LastUpdatedUtc.Kind != DateTimeKind.Utc))
            throw new ArgumentException("Inventory lot snapshots contain invalid identifiers, quantities, prices or timestamps.");
        if (request.InventoryLots.GroupBy(x => x.LotId).Any(x => x.Count() > 1))
            throw new ArgumentException("Inventory lot identifiers must be unique.");
        if (request.DemandHistory.Any(x => x.ProductId == Guid.Empty || x.BranchId == Guid.Empty || x.UnitsSold < 0))
            throw new ArgumentException("Demand observations contain invalid identifiers or quantities.");
        if (request.ProducerOffers.Any(x => x.ProducerId == Guid.Empty || x.ProductId == Guid.Empty ||
            x.AvailableUnits < 0 || x.UnitPrice < 0 || x.LeadTimeDays < 0 ||
            x.ServiceableBranchIds is null || x.ServiceableBranchIds.Count == 0 ||
            x.ServiceableBranchIds.Any(branchId => branchId == Guid.Empty) ||
            x.ServiceableBranchIds.Distinct().Count() != x.ServiceableBranchIds.Count ||
            x.MinimumOrderQuantity is <= 0 || x.OrderMultipleUnits is <= 0))
            throw new ArgumentException("Producer offers contain invalid identifiers, quantities, prices, lead times or procurement terms.");
        if (request.InboundPurchaseOrders?.Any(x => x.ProductId == Guid.Empty || x.BranchId == Guid.Empty || x.OutstandingUnits <= 0) == true)
            throw new ArgumentException("Inbound purchase-order snapshots must contain valid product/branch IDs and positive outstanding quantities.");
        if (request.ProducerOffers.GroupBy(x => (x.ProducerId, x.ProductId)).Any(x => x.Count() > 1))
            throw new ArgumentException("A producer may have only one capacity offer per product in a planning snapshot.");
    }
}
