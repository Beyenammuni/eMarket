namespace eMarket.Application.AI.Merchant;

/// <summary>
/// Estimates lot-level expiry exposure using FEFO and observed recent sales.
/// The markdown ceiling preserves a configured gross-margin floor; it does not estimate price elasticity or optimal discount.
/// </summary>
public static class MerchantExpiryWasteOpportunityBuilder
{
    public static IReadOnlyList<MerchantExpiryWasteOpportunity> Build(
        IReadOnlyList<MerchantExpiryLotCandidate> candidates,
        DateOnly asOfDate,
        int maximumExpiryHorizonDays = 30,
        decimal minimumMarginPercent = 0m)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        if (maximumExpiryHorizonDays is < 1 or > 90)
            throw new ArgumentOutOfRangeException(nameof(maximumExpiryHorizonDays));
        if (minimumMarginPercent is < 0m or >= 100m)
            throw new ArgumentOutOfRangeException(nameof(minimumMarginPercent));

        if (candidates.Select(candidate => candidate.LotId).Distinct().Count() != candidates.Count)
            throw new ArgumentException("Lot identifiers must be unique.", nameof(candidates));

        foreach (var candidate in candidates)
        {
            if (candidate.LotId == Guid.Empty || candidate.ProductId == Guid.Empty ||
                candidate.AvailableUnits < 0 || candidate.UnitsLast30Days < 0 ||
                (candidate.VariantId == Guid.Empty) ||
                candidate.CurrentUnitPrice < 0m ||
                (candidate.UnitCost.HasValue && candidate.UnitCost.Value < 0m))
                throw new ArgumentException("Lot, product, quantity, sales and price inputs must be valid.", nameof(candidates));
        }

        var opportunities = new List<MerchantExpiryWasteOpportunity>();
        foreach (var productLots in candidates
            .GroupBy(candidate => (candidate.ProductId, candidate.VariantId))
            .OrderBy(group => group.Key.ProductId)
            .ThenBy(group => group.Key.VariantId))
        {
            var salesTotals = productLots.Select(candidate => candidate.UnitsLast30Days).Distinct().ToArray();
            if (salesTotals.Length != 1)
                throw new ArgumentException("Product/variant-level 30-day sales must be consistent across all lot candidates.", nameof(candidates));
                throw new ArgumentException("Product-level 30-day sales must be consistent across all lot candidates.", nameof(candidates));

            var unitsLast30Days = salesTotals[0];
            var dailySalesRate = unitsLast30Days / 30m;
            var orderedLots = productLots
                .Where(candidate => candidate.ExpiryDate.HasValue && candidate.AvailableUnits > 0)
                .OrderBy(candidate => candidate.ExpiryDate)
                .ThenBy(candidate => candidate.ReceivedAtUtc)
                .ThenBy(candidate => candidate.LotId)
                .ToArray();

            var eligibleLots = orderedLots
                .Where(lot =>
                {
                    var days = lot.ExpiryDate!.Value.DayNumber - asOfDate.DayNumber;
                    return days >= 0 &&
                           days <= maximumExpiryHorizonDays &&
                           !lot.IsBlocked &&
                           lot.StorageVerified;
                })
                .ToArray();

            var remainingByLot = eligibleLots.ToDictionary(
                lot => lot.LotId,
                lot => (decimal)lot.AvailableUnits);

            if (eligibleLots.Length > 0)
            {
                var lastExpiryDate = eligibleLots.Max(lot => lot.ExpiryDate!.Value);
                for (var date = asOfDate; date <= lastExpiryDate; date = date.AddDays(1))
                {
                    var demandRemaining = dailySalesRate;
                    foreach (var lot in eligibleLots)
                    {
                        if (lot.ExpiryDate!.Value < date || demandRemaining <= 0m)
                            continue;

                        var remaining = remainingByLot[lot.LotId];
                        if (remaining <= 0m)
                            continue;

                        var sold = Math.Min(remaining, demandRemaining);
                        remainingByLot[lot.LotId] = remaining - sold;
                        demandRemaining -= sold;
                    }
                }
            }

            foreach (var lot in orderedLots)
            {
                var daysUntilExpiry = lot.ExpiryDate!.Value.DayNumber - asOfDate.DayNumber;
                if (daysUntilExpiry > maximumExpiryHorizonDays)
                    continue;

                decimal? knownCostExposure = lot.UnitCost.HasValue
                    ? decimal.Round(lot.UnitCost.Value * lot.AvailableUnits, 2, MidpointRounding.AwayFromZero)
                    : null;

                if (daysUntilExpiry < 0)
                {
                    opportunities.Add(CreateOpportunity(
                        lot, daysUntilExpiry, dailySalesRate, lot.AvailableUnits,
                        "Expired", false, null, null, null, knownCostExposure,
                        "This lot is past its expiry date. Do not discount or sell it; block it and follow the applicable food-safety disposal procedure."));
                    continue;
                }

                if (lot.VariantId.HasValue && !lot.IsVariantActive)
                {
                    opportunities.Add(CreateOpportunity(
                        lot, daysUntilExpiry, dailySalesRate, lot.AvailableUnits,
                        "VariantInactive", false, null, null, null, knownCostExposure,
                        "This product variant is inactive. Do not recommend selling or discounting its remaining lots until the variant is reactivated or the inventory is otherwise resolved."));
                    continue;
                }

                if (lot.IsBlocked || !lot.StorageVerified)
                {
                    opportunities.Add(CreateOpportunity(
                        lot, daysUntilExpiry, dailySalesRate, lot.AvailableUnits,
                        "StorageReviewRequired", false, null, null, null, knownCostExposure,
                        "This lot is not eligible for sale. Resolve the block or complete storage verification before considering any markdown."));
                    continue;
                }

                if (unitsLast30Days == 0)
                {
                    var zeroDemandIsObserved = lot.HasCompleteSalesWindow;
                    opportunities.Add(CreateOpportunity(
                        lot, daysUntilExpiry, dailySalesRate, 0,
                        zeroDemandIsObserved ? "ZeroObservedDemand" : "DemandHistoryInsufficient",
                        false, null, null, null, null,
                        zeroDemandIsObserved
                            ? "A complete 30-day window confirms zero fulfilled sales for this variant. No markdown is recommended from zero observed demand; review assortment and stock manually."
                            : "A complete 30-day demand window is unavailable. Missing days are not treated as zero sales, so expiry exposure cannot be estimated and no markdown is recommended."));
                    opportunities.Add(CreateOpportunity(
                        lot, daysUntilExpiry, dailySalesRate, 0,
                        "DemandHistoryInsufficient", false, null, null, null, null,
                        "No units were sold in the recent 30-day window. Expiry exposure cannot be estimated from this history; review stock and data coverage manually. No markdown is recommended."));
                    continue;
                }

                var sellingDays = daysUntilExpiry + 1;
                var expectedDemandBeforeExpiry = dailySalesRate * sellingDays;
                var remainingUnits = remainingByLot.GetValueOrDefault(lot.LotId, lot.AvailableUnits);
                var atRiskUnits = Math.Min(
                    lot.AvailableUnits,
                    (int)decimal.Ceiling(remainingUnits));

                if (atRiskUnits == 0)
                    continue;

                var costCurrencyMatches = lot.UnitCost.HasValue &&
                    !string.IsNullOrWhiteSpace(lot.CostCurrency) &&
                    string.Equals(lot.CostCurrency, lot.CurrentCurrency, StringComparison.OrdinalIgnoreCase);

                decimal? floorPrice = null;
                decimal? maximumSafeDiscountPercent = null;
                decimal? atRiskCostExposure = lot.UnitCost.HasValue
                    ? decimal.Round(lot.UnitCost.Value * atRiskUnits, 2, MidpointRounding.AwayFromZero)
                    : null;
                var markdownEligible = false;
                string markdownReason;

                if (costCurrencyMatches)
                {
                    floorPrice = decimal.Round(
                        lot.UnitCost!.Value / (1m - minimumMarginPercent / 100m),
                        2,
                        MidpointRounding.AwayFromZero);

                    if (lot.CurrentUnitPrice > 0m && floorPrice.Value < lot.CurrentUnitPrice)
                    {
                        maximumSafeDiscountPercent = decimal.Round(
                            (lot.CurrentUnitPrice - floorPrice.Value) / lot.CurrentUnitPrice * 100m,
                            2,
                            MidpointRounding.AwayFromZero);
                        markdownEligible = maximumSafeDiscountPercent.HasValue && maximumSafeDiscountPercent.Value > 0m;
                        markdownReason = markdownEligible
                            ? "A cost-backed maximum discount is available. This is a gross-margin-preserving ceiling, not an optimized discount or a predicted sell-through lift."
                            : "No positive markdown is available above the configured gross-margin floor.";
                    }
                    else
                    {
                        maximumSafeDiscountPercent = 0m;
                        markdownReason = "The current selling price is at or below the configured gross-margin floor; a markdown would breach that floor.";
                    }
                }
                else
                {
                    markdownReason = lot.UnitCost.HasValue
                        ? "The recorded lot cost currency does not match the selling price currency. A markdown floor cannot be calculated until the currencies are reconciled."
                        : "Lot-specific unit cost is missing. Record a verified cost before calculating a safe markdown.";
                }

                opportunities.Add(CreateOpportunity(
                    lot, daysUntilExpiry, dailySalesRate, atRiskUnits,
                    "AtRisk", markdownEligible, expectedDemandBeforeExpiry,
                    floorPrice, maximumSafeDiscountPercent, atRiskCostExposure,
                    markdownReason));
            }
        }

        return opportunities
            .OrderBy(item => item.DaysUntilExpiry)
            .ThenByDescending(item => item.AtRiskUnits)
            .ThenBy(item => item.ProductName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.LotCode, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static MerchantExpiryWasteOpportunity CreateOpportunity(
        MerchantExpiryLotCandidate lot,
        int daysUntilExpiry,
        decimal dailySalesRate,
        int atRiskUnits,
        string status,
        bool markdownEligible,
        decimal? expectedDemandBeforeExpiry,
        decimal? floorPrice,
        decimal? maximumSafeDiscountPercent,
        decimal? atRiskCostExposure,
        string markdownReason)
        => new(
            lot.LotId,
            lot.ProductId,
            lot.ProductName,
            lot.LotCode,
            lot.ExpiryDate!.Value,
            daysUntilExpiry,
            lot.AvailableUnits,
            dailySalesRate,
            expectedDemandBeforeExpiry,
            atRiskUnits,
            status,
            lot.UnitCost,
            lot.CostCurrency,
            lot.CurrentUnitPrice,
            lot.CurrentCurrency,
            floorPrice,
            maximumSafeDiscountPercent,
            atRiskCostExposure,
            markdownEligible,
            markdownReason,
            lot.VariantId);
}

public sealed record MerchantExpiryLotCandidate(
    Guid LotId,
    Guid ProductId,
    string ProductName,
    string LotCode,
    DateTime ReceivedAtUtc,
    DateOnly? ExpiryDate,
    int AvailableUnits,
    bool IsBlocked,
    bool StorageVerified,
    decimal? UnitCost,
    string? CostCurrency,
    decimal CurrentUnitPrice,
    string CurrentCurrency,
    int UnitsLast30Days,
    Guid? VariantId = null,
    bool IsVariantActive = true,
    bool HasCompleteSalesWindow = false);

public sealed record MerchantExpiryWasteOpportunity(
    Guid LotId,
    Guid ProductId,
    string ProductName,
    string LotCode,
    DateOnly ExpiryDate,
    int DaysUntilExpiry,
    int AvailableUnits,
    decimal DailySalesRate,
    decimal? ExpectedDemandBeforeExpiry,
    int AtRiskUnits,
    string Status,
    decimal? UnitCost,
    string? CostCurrency,
    decimal CurrentUnitPrice,
    string CurrentCurrency,
    decimal? MinimumSellingPrice,
    decimal? MaximumSafeDiscountPercent,
    decimal? AtRiskCostExposure,
    bool MarkdownEligible,
    string MarkdownReason,
    Guid? VariantId = null);
