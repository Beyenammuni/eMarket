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
        if (minimumMarginPercent is < 0m or > 100m)
            throw new ArgumentOutOfRangeException(nameof(minimumMarginPercent));

        foreach (var candidate in candidates)
        {
            if (candidate.LotId == Guid.Empty || candidate.ProductId == Guid.Empty ||
                candidate.AvailableUnits < 0 || candidate.UnitsLast30Days < 0 ||
                candidate.CurrentUnitPrice < 0m ||
                (candidate.UnitCost.HasValue && candidate.UnitCost.Value < 0m))
                throw new ArgumentException("Lot, product, quantity, sales and price inputs must be valid.", nameof(candidates));
        }

        var opportunities = new List<MerchantExpiryWasteOpportunity>();
        foreach (var productLots in candidates
            .GroupBy(candidate => candidate.ProductId)
            .OrderBy(group => group.Key))
        {
            var dailySalesRate = productLots.First().UnitsLast30Days / 30m;
            var priorEligibleLotUnits = 0;

            foreach (var lot in productLots
                .Where(candidate => candidate.ExpiryDate.HasValue)
                .OrderBy(candidate => candidate.ExpiryDate)
                .ThenBy(candidate => candidate.ReceivedAtUtc)
                .ThenBy(candidate => candidate.LotId))
            {
                var daysUntilExpiry = lot.ExpiryDate!.Value.DayNumber - asOfDate.DayNumber;
                if (daysUntilExpiry > maximumExpiryHorizonDays || lot.AvailableUnits == 0)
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

                if (lot.IsBlocked || !lot.StorageVerified)
                {
                    opportunities.Add(CreateOpportunity(
                        lot, daysUntilExpiry, dailySalesRate, lot.AvailableUnits,
                        "StorageReviewRequired", false, null, null, null, knownCostExposure,
                        "This lot is not eligible for sale. Resolve the block or complete storage verification before considering any markdown."));
                    continue;
                }

                var sellingDays = daysUntilExpiry + 1;
                var expectedDemandBeforeExpiry = dailySalesRate * sellingDays;
                var demandAvailableForThisLot = Math.Max(0m, expectedDemandBeforeExpiry - priorEligibleLotUnits);
                var expectedUnitsSoldFromThisLot = Math.Min(
                    lot.AvailableUnits,
                    (int)decimal.Floor(demandAvailableForThisLot));
                var atRiskUnits = Math.Max(0, lot.AvailableUnits - expectedUnitsSoldFromThisLot);

                priorEligibleLotUnits = checked(priorEligibleLotUnits + lot.AvailableUnits);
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
                        lot.UnitCost!.Value * (1m + minimumMarginPercent / 100m),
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
                            ? "A cost-backed maximum discount is available. This is a margin-preserving ceiling, not an optimized discount or a predicted sell-through lift."
                            : "No positive markdown is available above the configured margin floor.";
                    }
                    else
                    {
                        maximumSafeDiscountPercent = 0m;
                        markdownReason = "The current selling price is at or below the configured cost-plus-margin floor; a markdown would breach that floor.";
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
            markdownReason);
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
    int UnitsLast30Days);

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
    string MarkdownReason);
