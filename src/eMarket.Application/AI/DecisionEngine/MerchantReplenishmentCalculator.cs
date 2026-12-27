using System;
using System.Collections.Generic;
using System.Linq;

namespace eMarket.Application.AI.DecisionEngine;

public sealed record ReplenishmentDemandSample(DateOnly Date, int? UnitsSold);

public sealed record LeadTimeReplenishmentResult(
    int ServiceLevelPercent,
    int LeadTimeDays,
    decimal AverageDailyDemand,
    decimal DailyDemandStandardDeviation,
    decimal LeadTimeDemand,
    int SafetyStockUnits,
    int ReorderPointUnits,
    int EligibleOnHandUnits,
    int AcceptedInboundUnits,
    int InventoryPositionUnits,
    int SuggestedOrderUnits,
    int SupplierAvailableUnits,
    int SupplierCapacityShortfallUnits,
    int? MinimumOrderQuantity,
    int? OrderMultipleUnits,
    bool SupplierCanFulfilSuggestion);

/// <summary>
/// Deterministic advisory replenishment calculation using complete daily observations,
/// a normal-approximation z score, supplier lead time and declared order constraints.
/// It does not create orders or mutate stock.
/// </summary>
public static class MerchantReplenishmentCalculator
{
    public static LeadTimeReplenishmentResult Calculate(
        IReadOnlyList<ReplenishmentDemandSample> dailySamples,
        int serviceLevelPercent,
        int leadTimeDays,
        int eligibleOnHandUnits,
        int acceptedInboundUnits,
        int supplierAvailableUnits,
        int? minimumOrderQuantity = null,
        int? orderMultipleUnits = null,
        decimal? averageDailyDemandOverride = null)
    {
        ArgumentNullException.ThrowIfNull(dailySamples);
        if (dailySamples.Count < 14)
            throw new ArgumentException("At least 14 complete daily observations are required.", nameof(dailySamples));
        if (dailySamples.Any(x => !x.UnitsSold.HasValue))
            throw new ArgumentException("Missing daily observations are unknown and cannot be treated as zero demand.", nameof(dailySamples));
        if (dailySamples.Any(x => x.UnitsSold!.Value < 0))
            throw new ArgumentException("Daily demand cannot be negative.", nameof(dailySamples));
        var orderedDates = dailySamples.Select(x => x.Date).OrderBy(x => x).ToArray();
        if (orderedDates.Distinct().Count() != dailySamples.Count)
            throw new ArgumentException("Daily demand dates must be unique.", nameof(dailySamples));
        if (orderedDates[^1].DayNumber - orderedDates[0].DayNumber + 1 != dailySamples.Count)
            throw new ArgumentException("Daily demand observations must cover consecutive calendar days.", nameof(dailySamples));
        if (serviceLevelPercent is not (90 or 95 or 97 or 99))
            throw new ArgumentOutOfRangeException(nameof(serviceLevelPercent), "Supported service levels are 90, 95, 97 and 99 percent.");
        if (leadTimeDays is < 0 or > 365)
            throw new ArgumentOutOfRangeException(nameof(leadTimeDays));
        if (eligibleOnHandUnits < 0 || acceptedInboundUnits < 0 || supplierAvailableUnits < 0)
            throw new ArgumentOutOfRangeException(nameof(eligibleOnHandUnits));
        if (minimumOrderQuantity is <= 0)
            throw new ArgumentOutOfRangeException(nameof(minimumOrderQuantity));
        if (orderMultipleUnits is <= 0)
            throw new ArgumentOutOfRangeException(nameof(orderMultipleUnits));

        if (averageDailyDemandOverride is < 0m)
            throw new ArgumentOutOfRangeException(nameof(averageDailyDemandOverride));

        var values = dailySamples.Select(x => (decimal)x.UnitsSold!.Value).ToArray();
        var lookbackMean = values.Average();
        // The recent 7-day mean may set the demand level, while variability is
        // estimated around the mean of the complete lookback sample.
        var average = averageDailyDemandOverride ?? lookbackMean;
        var squaredDeviation = values.Sum(x => (x - lookbackMean) * (x - lookbackMean));
        var standardDeviation = (decimal)Math.Sqrt((double)(squaredDeviation / (values.Length - 1)));

        var zScore = serviceLevelPercent switch
        {
            90 => 1.281551565545m,
            95 => 1.644853626951m,
            97 => 1.880793608151m,
            99 => 2.326347874041m,
            _ => throw new ArgumentOutOfRangeException(nameof(serviceLevelPercent))
        };

        var leadTimeDemand = decimal.Ceiling(average * leadTimeDays);
        var safetyStock = decimal.ToInt32(decimal.Ceiling(zScore * standardDeviation * (decimal)Math.Sqrt(leadTimeDays)));
        var reorderPoint = checked(decimal.ToInt32(leadTimeDemand) + safetyStock);
        var inventoryPosition = checked(eligibleOnHandUnits + acceptedInboundUnits);
        var shortage = Math.Max(0, reorderPoint - inventoryPosition);

        long suggested = shortage;
        if (suggested > 0 && minimumOrderQuantity.HasValue)
            suggested = Math.Max(suggested, minimumOrderQuantity.Value);
        if (suggested > 0 && orderMultipleUnits.HasValue)
        {
            var multiple = orderMultipleUnits.Value;
            suggested = ((suggested + multiple - 1) / multiple) * multiple;
        }
        if (suggested > int.MaxValue)
            throw new OverflowException("Calculated replenishment quantity exceeds the supported integer range.");

        var suggestedUnits = (int)suggested;
        var capacityShortfall = Math.Max(0, suggestedUnits - supplierAvailableUnits);

        return new LeadTimeReplenishmentResult(
            serviceLevelPercent, leadTimeDays,
            decimal.Round(average, 3), decimal.Round(standardDeviation, 3),
            leadTimeDemand, safetyStock, reorderPoint,
            eligibleOnHandUnits, acceptedInboundUnits, inventoryPosition,
            suggestedUnits, supplierAvailableUnits, capacityShortfall,
            minimumOrderQuantity, orderMultipleUnits, capacityShortfall == 0);
    }
}
