using Pazora.ResearchCatalog.Models;

namespace Pazora.ResearchCatalog.Services;

/// <summary>
/// Replays a periodic-review (s, S) replenishment policy against explicitly synthetic
/// latent demand. The policy sees only its configured forecast; it never reads future demand.
/// </summary>
public sealed class SyntheticReplenishmentPolicyReplay
{
    public SyntheticReplenishmentReplayResult Evaluate(
        SyntheticDemandSimulationDatasetV2 dataset,
        SyntheticReplenishmentReplayOptions options)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        ArgumentNullException.ThrowIfNull(options);
        Validate(dataset, options);

        var productResults = dataset.Records
            .GroupBy(record => (record.ExternalProductId, record.ExternalVariantId))
            .OrderBy(group => group.Key.ExternalProductId, StringComparer.Ordinal)
            .ThenBy(group => group.Key.ExternalVariantId, StringComparer.Ordinal)
            .Select(group => EvaluateProduct(group.OrderBy(record => record.Date).ToArray(), options))
            .ToArray();

        var totalDemand = productResults.Sum(result => result.LatentDemandUnits);
        var totalFulfilled = productResults.Sum(result => result.FulfilledUnits);
        var totalLost = productResults.Sum(result => result.LostSalesUnits);

        return new SyntheticReplenishmentReplayResult(
            IsSynthetic: true,
            Warning: "SYNTHETIC SCENARIO ONLY. Results are generated from simulated latent demand and configured policy assumptions; they are not retailer observations or commercial performance evidence.",
            DatasetId: dataset.DatasetId,
            Options: options,
            ProductCount: productResults.Length,
            DaysSimulated: dataset.Records.Select(record => record.Date).Distinct().Count(),
            LatentDemandUnits: totalDemand,
            FulfilledUnits: totalFulfilled,
            LostSalesUnits: totalLost,
            FillRatePercent: totalDemand == 0 ? null : Math.Round((decimal)totalFulfilled / totalDemand * 100m, 2),
            StockoutDays: productResults.Sum(result => result.StockoutDays),
            AverageOnHandInventoryUnits: Math.Round(productResults.Sum(result => result.AverageOnHandInventoryUnits), 2),
            EndingOnHandInventoryUnits: productResults.Sum(result => result.EndingOnHandInventoryUnits),
            OrdersPlaced: productResults.Sum(result => result.OrdersPlaced),
            UnitsOrdered: productResults.Sum(result => result.UnitsOrdered),
            SupplierCapacityShortfallUnits: productResults.Sum(result => result.SupplierCapacityShortfallUnits),
            HoldingCost: productResults.Sum(result => result.HoldingCost),
            OutstandingPipelineUnits: productResults.Sum(result => result.OutstandingPipelineUnits),
            Products: productResults);
    }

    private static SyntheticProductReplenishmentReplayResult EvaluateProduct(
        IReadOnlyList<SyntheticDemandSimulationRecordV2> records,
        SyntheticReplenishmentReplayOptions options)
    {
        var first = records[0];
        var onHand = options.InitialInventoryUnits;
        var arrivals = new Dictionary<int, int>();
        var totalDemand = 0;
        var fulfilled = 0;
        var lost = 0;
        var stockoutDays = 0;
        var orders = 0;
        var unitsOrdered = 0;
        var capacityShortfall = 0;
        var inventorySum = 0m;
        var holdingCost = 0m;

        for (var dayIndex = 0; dayIndex < records.Count; dayIndex++)
        {
            if (arrivals.Remove(dayIndex, out var received))
                onHand = checked(onHand + received);

            var inventoryPosition = checked(onHand + arrivals
                .Where(pair => pair.Key > dayIndex)
                .Sum(pair => pair.Value));

            var reorderPoint = checked((int)Math.Ceiling(
                options.ForecastDailyDemandUnits * options.LeadTimeDays + options.SafetyStockUnits));
            var orderUpToLevel = checked((int)Math.Ceiling(
                options.ForecastDailyDemandUnits * (options.LeadTimeDays + options.ReviewPeriodDays) +
                options.SafetyStockUnits));

            if (dayIndex % options.ReviewPeriodDays == 0 &&
                options.PolicyType != SyntheticReplenishmentPolicyType.NoReplenishment &&
                inventoryPosition <= reorderPoint)
            {
                var requested = options.PolicyType switch
                {
                    SyntheticReplenishmentPolicyType.OrderUpToLevel => Math.Max(0, orderUpToLevel - inventoryPosition),
                    SyntheticReplenishmentPolicyType.FixedOrderQuantity => options.FixedOrderQuantityUnits,
                    _ => 0
                };
                var ordered = Math.Min(requested, options.SupplierCapacityPerOrderUnits);
                if (ordered > 0)
                {
                    var arrivalDay = checked(dayIndex + options.LeadTimeDays);
                    arrivals[arrivalDay] = checked(arrivals.GetValueOrDefault(arrivalDay) + ordered);
                    orders++;
                    unitsOrdered = checked(unitsOrdered + ordered);
                }

                capacityShortfall = checked(capacityShortfall + requested - ordered);
            }

            var demand = checked((int)Math.Round(
                records[dayIndex].LatentDemandQuantity * options.DemandMultiplier,
                MidpointRounding.AwayFromZero));
            var sales = Math.Min(onHand, demand);
            var lostToday = demand - sales;
            onHand -= sales;

            totalDemand = checked(totalDemand + demand);
            fulfilled = checked(fulfilled + sales);
            lost = checked(lost + lostToday);
            if (lostToday > 0)
                stockoutDays++;

            inventorySum += onHand;
            holdingCost += onHand * options.HoldingCostPerUnitPerDay;
        }

        return new SyntheticProductReplenishmentReplayResult(
            first.ExternalProductId,
            first.ExternalVariantId,
            first.ProductName,
            first.VariantName,
            records.Count,
            totalDemand,
            fulfilled,
            lost,
            totalDemand == 0 ? null : Math.Round((decimal)fulfilled / totalDemand * 100m, 2),
            stockoutDays,
            Math.Round(inventorySum / records.Count, 2),
            onHand,
            orders,
            unitsOrdered,
            capacityShortfall,
            Math.Round(holdingCost, 2),
            arrivals.Where(pair => pair.Key >= records.Count).Sum(pair => pair.Value));
    }

    private static void Validate(
        SyntheticDemandSimulationDatasetV2 dataset,
        SyntheticReplenishmentReplayOptions options)
    {
        if (!dataset.IsSynthetic || dataset.DatasetType != "SyntheticDemandInventorySimulation" ||
            dataset.SchemaVersion != 2)
            throw new ArgumentException("Only explicitly synthetic demand simulation v2 datasets are accepted.", nameof(dataset));
        if (string.IsNullOrWhiteSpace(dataset.DatasetId))
            throw new ArgumentException("Dataset ID is required.", nameof(dataset));
        if (dataset.Records.Count == 0)
            throw new ArgumentException("The simulation dataset contains no records.", nameof(dataset));
        if (options.LeadTimeDays is < 1 or > 90)
            throw new ArgumentOutOfRangeException(nameof(options.LeadTimeDays), "Lead time must be between 1 and 90 days.");
        if (options.ReviewPeriodDays is < 1 or > 30)
            throw new ArgumentOutOfRangeException(nameof(options.ReviewPeriodDays), "Review period must be between 1 and 30 days.");
        if (options.InitialInventoryUnits < 0 || options.SafetyStockUnits < 0 ||
            options.SupplierCapacityPerOrderUnits < 1)
            throw new ArgumentException("Inventory and safety stock must be nonnegative; supplier capacity must be positive.", nameof(options));
        if (!double.IsFinite(options.ForecastDailyDemandUnits) || options.ForecastDailyDemandUnits is < 0 or > 100_000 ||
            !double.IsFinite(options.DemandMultiplier) || options.DemandMultiplier is < 0 or > 100)
            throw new ArgumentException("Forecast and demand multiplier must be finite and nonnegative.", nameof(options));
        if (!Enum.IsDefined(options.PolicyType))
            throw new ArgumentOutOfRangeException(nameof(options.PolicyType));
        if (options.PolicyType == SyntheticReplenishmentPolicyType.FixedOrderQuantity &&
            options.FixedOrderQuantityUnits < 1)
            throw new ArgumentOutOfRangeException(nameof(options.FixedOrderQuantityUnits));
        if (options.HoldingCostPerUnitPerDay < 0)
            throw new ArgumentOutOfRangeException(nameof(options.HoldingCostPerUnitPerDay));

        foreach (var product in dataset.Records.GroupBy(record => (record.ExternalProductId, record.ExternalVariantId)))
        {
            var ordered = product.OrderBy(record => record.Date).ToArray();
            var expectedDays = dataset.ToDate.DayNumber - dataset.FromDate.DayNumber + 1;
            if (ordered.Length != expectedDays ||
                ordered[0].Date != dataset.FromDate ||
                ordered[^1].Date != dataset.ToDate)
                throw new ArgumentException("Every product/variant must cover the dataset's complete declared date range.", nameof(dataset));
            if (ordered.Any(record => record.LatentDemandQuantity < 0))
                throw new ArgumentException("Latent demand cannot be negative.", nameof(dataset));
            if (ordered.Select(record => record.Date).Distinct().Count() != ordered.Length)
                throw new ArgumentException("Each product/variant must have exactly one record per date.", nameof(dataset));
            for (var index = 1; index < ordered.Length; index++)
            {
                if (ordered[index].Date != ordered[index - 1].Date.AddDays(1))
                    throw new ArgumentException("Product/variant demand dates must be contiguous; missing days are not imputed.", nameof(dataset));
            }
        }
    }
}

public enum SyntheticReplenishmentPolicyType
{
    OrderUpToLevel = 0,
    FixedOrderQuantity = 1,
    NoReplenishment = 2
}

public sealed record SyntheticReplenishmentReplayOptions
{
    public SyntheticReplenishmentPolicyType PolicyType { get; init; } = SyntheticReplenishmentPolicyType.OrderUpToLevel;
    public int FixedOrderQuantityUnits { get; init; } = 5;

    /// <summary>Forecast supplied to the policy before replay; it is not derived from future latent demand.</summary>
    public double ForecastDailyDemandUnits { get; init; } = 2;
    public int LeadTimeDays { get; init; } = 3;
    public int ReviewPeriodDays { get; init; } = 1;
    public int InitialInventoryUnits { get; init; } = 20;
    public int SafetyStockUnits { get; init; } = 0;
    public int SupplierCapacityPerOrderUnits { get; init; } = 100;
    public double DemandMultiplier { get; init; } = 1;
    public decimal HoldingCostPerUnitPerDay { get; init; } = 0.01m;
}

public sealed record SyntheticProductReplenishmentReplayResult(
    string ExternalProductId,
    string? ExternalVariantId,
    string ProductName,
    string? VariantName,
    int DaysSimulated,
    int LatentDemandUnits,
    int FulfilledUnits,
    int LostSalesUnits,
    decimal? FillRatePercent,
    int StockoutDays,
    decimal AverageOnHandInventoryUnits,
    int EndingOnHandInventoryUnits,
    int OrdersPlaced,
    int UnitsOrdered,
    int SupplierCapacityShortfallUnits,
    decimal HoldingCost,
    int OutstandingPipelineUnits);

public sealed record SyntheticReplenishmentReplayResult(
    bool IsSynthetic,
    string Warning,
    string DatasetId,
    SyntheticReplenishmentReplayOptions Options,
    int ProductCount,
    int DaysSimulated,
    int LatentDemandUnits,
    int FulfilledUnits,
    int LostSalesUnits,
    decimal? FillRatePercent,
    int StockoutDays,
    decimal AverageOnHandInventoryUnits,
    int EndingOnHandInventoryUnits,
    int OrdersPlaced,
    int UnitsOrdered,
    int SupplierCapacityShortfallUnits,
    decimal HoldingCost,
    int OutstandingPipelineUnits,
    IReadOnlyList<SyntheticProductReplenishmentReplayResult> Products);
