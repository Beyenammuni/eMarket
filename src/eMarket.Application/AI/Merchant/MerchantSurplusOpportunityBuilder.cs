using eMarket.Application.Common.IRepositories;

namespace eMarket.Application.AI.Merchant;

/// <summary>
/// Produces review candidates for possible excess inventory using only observed
/// stock and completed sales. This is not an expiry or food-waste detector.
/// </summary>
public static class MerchantSurplusOpportunityBuilder
{
    private const decimal MinimumCoverDays = 30m;
    private const decimal PlanningHorizonDays = 14m;

    public static IReadOnlyList<MerchantSurplusOpportunity> Build(
        IReadOnlyList<MerchantProductSignal> signals)
    {
        ArgumentNullException.ThrowIfNull(signals);

        if (signals.Any(signal => signal is null))
            throw new ArgumentException("Product signals cannot contain null entries.", nameof(signals));
        if (signals.Select(signal => signal.ProductId).Distinct().Count() != signals.Count)
            throw new ArgumentException("Product signals must contain one row per product.", nameof(signals));

        var opportunities = new List<MerchantSurplusOpportunity>();

        foreach (var signal in signals)
        {
            if (signal.ProductId == Guid.Empty ||
                string.IsNullOrWhiteSpace(signal.ProductName) ||
                signal.AvailableStock < 0 ||
                signal.UnitsLast30Days < 0 ||
                signal.UnitsPrevious30Days < 0)
            {
                throw new ArgumentException(
                    "Product identifiers, stock and sales quantities must be valid.",
                    nameof(signals));
            }

            if (signal.AvailableStock == 0)
                continue;

            if (signal.UnitsLast30Days == 0)
            {
                if (signal.UnitsPrevious30Days == 0)
                    continue;

                opportunities.Add(new MerchantSurplusOpportunity(
                    signal.ProductId,
                    signal.ProductName,
                    signal.AvailableStock,
                    Estimated14DayDemand: 0,
                    EstimatedExcessUnits: 0,
                    EstimatedStockCoverDays: null,
                    Signal: "No sales in the latest 30 days were observed despite sales in the previous 30 days; current demand evidence is insufficient to quantify surplus.",
                    RecommendedAction: "Do not treat all available stock as excess. Verify sales-feed completeness, stockout history, product availability and expiry before deciding on markdown, bundle or donation.",
                    Confidence: "Insufficient recent demand history",
                    RequiresExpiryReview: true));

                continue;
            }

            var dailySalesRate = signal.UnitsLast30Days / 30m;
            var stockCoverDays = signal.AvailableStock / dailySalesRate;

            if (stockCoverDays < MinimumCoverDays)
                continue;

            var estimated14DayDemand = (int)decimal.Ceiling(
                dailySalesRate * PlanningHorizonDays);
            var estimatedExcess = Math.Max(
                0,
                signal.AvailableStock - estimated14DayDemand);

            if (estimatedExcess == 0)
                continue;

            var confidence = signal.UnitsPrevious30Days > 0
                ? "Moderate"
                : "Low";

            opportunities.Add(new MerchantSurplusOpportunity(
                signal.ProductId,
                signal.ProductName,
                signal.AvailableStock,
                estimated14DayDemand,
                estimatedExcess,
                decimal.Round(stockCoverDays, 1),
                $"Current stock covers approximately {stockCoverDays:0.0} days at the latest 30-day sales rate.",
                "Review a controlled markdown, bundle or local promotion; verify expiry, storage and actual branch stock before acting.",
                confidence,
                RequiresExpiryReview: true));
        }

        return opportunities
            .OrderByDescending(x => x.EstimatedExcessUnits)
            .ThenBy(x => x.ProductName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.ProductId)
            .ToArray();
    }
}

/// <summary>
/// A decision-support signal, not an automatic discount or proof of food waste.
/// </summary>
public sealed record MerchantSurplusOpportunity(
    Guid ProductId,
    string ProductName,
    int AvailableUnits,
    int Estimated14DayDemand,
    int EstimatedExcessUnits,
    decimal? EstimatedStockCoverDays,
    string Signal,
    string RecommendedAction,
    string Confidence,
    bool RequiresExpiryReview);
