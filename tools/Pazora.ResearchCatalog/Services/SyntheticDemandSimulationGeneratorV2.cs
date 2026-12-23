using System.Text;
using Pazora.ResearchCatalog.Models;

namespace Pazora.ResearchCatalog.Services;

/// <summary>
/// Generates explicitly synthetic demand and inventory scenarios. Catalog availability is
/// intentionally not used as historical inventory because it is only a point-in-time observation.
/// </summary>
public sealed class SyntheticDemandSimulationGeneratorV2(TimeProvider? timeProvider = null)
{
    private const int MaximumDateRangeDays = 366;
    private const int MaximumGeneratedRecords = 1_000_000;
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public SyntheticDemandSimulationDatasetV2 Generate(
        PublicCatalogSnapshot snapshot,
        DateOnly fromDate,
        DateOnly toDate,
        int randomSeed,
        SyntheticDemandSimulationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        options ??= new SyntheticDemandSimulationOptions();
        Validate(snapshot, fromDate, toDate, options);

        var items = new List<SimulationItem>();
        foreach (var product in snapshot.Products)
        {
            if (product.Variants.Count == 0)
            {
                items.Add(new SimulationItem(product.ExternalId, null, product.Name, null,
                    product.CategoryPath, product.Price, product.CurrencyCode));
                continue;
            }

            foreach (var variant in product.Variants)
            {
                items.Add(new SimulationItem(product.ExternalId, variant.ExternalId, product.Name,
                    variant.Name, product.CategoryPath, variant.Price, variant.CurrencyCode));
            }
        }

        var dayCount = toDate.DayNumber - fromDate.DayNumber + 1;
        var recordCount = checked(items.Count * dayCount);
        if (recordCount > MaximumGeneratedRecords)
            throw new ArgumentException($"Generation would create {recordCount} records; the limit is {MaximumGeneratedRecords}.");

        var records = new List<SyntheticDemandSimulationRecordV2>(recordCount);
        foreach (var item in items)
        {
            var random = new StableRandom(CreateStableSeed(randomSeed, item));
            var closingInventory = options.InitialInventoryUnits;

            for (var offset = 0; offset < dayCount; offset++)
            {
                var date = fromDate.AddDays(offset);
                var openingInventory = closingInventory;
                var replenishment = offset == 0
                    ? 0
                    : Math.Min(options.DailyReplenishmentUnits,
                        options.MaximumInventoryUnits - openingInventory);
                var availableInventory = checked(openingInventory + replenishment);

                var promotion = random.NextDouble() < options.PromotionProbabilityPerDay;
                var discount = promotion ? options.PromotionDiscountRate : 0d;
                var unitPrice = decimal.Round(
                    item.BasePrice * (decimal)(1d - discount), 2, MidpointRounding.AwayFromZero);

                var productMultiplier = options.ProductDemandMultipliers.TryGetValue(
                    item.ProductId, out var configuredProductMultiplier) ? configuredProductMultiplier : 1d;
                var categoryMultiplier = options.CategoryDemandMultipliers.TryGetValue(
                    item.CategoryPath, out var configuredCategoryMultiplier) ? configuredCategoryMultiplier : 1d;
                var weekdayMultiplier = options.WeekdayMultipliers[(int)date.DayOfWeek];
                var trendMultiplier = 1d + options.AnnualTrendRate * offset / 365d;
                var seasonalMultiplier = 1d + options.AnnualSeasonalityAmplitude *
                    Math.Sin(2d * Math.PI * (date.DayOfYear - 1) / 365.2425d);
                var priceMultiplier = promotion
                    ? Math.Pow(1d - discount, -options.PromotionPriceElasticity)
                    : 1d;
                var meanDemand = options.BaselineDailyDemand * productMultiplier * categoryMultiplier *
                    weekdayMultiplier * trendMultiplier * seasonalMultiplier * priceMultiplier;
                var latentDemand = SamplePoisson(ref random, meanDemand);
                var realizedSales = Math.Min(latentDemand, availableInventory);
                var lostSales = latentDemand - realizedSales;
                closingInventory = availableInventory - realizedSales;
                var revenue = decimal.Round(unitPrice * realizedSales, 2, MidpointRounding.AwayFromZero);

                records.Add(new SyntheticDemandSimulationRecordV2
                {
                    Date = date,
                    ExternalProductId = item.ProductId,
                    ExternalVariantId = item.VariantId,
                    ProductName = item.ProductName,
                    VariantName = item.VariantName,
                    CategoryPath = item.CategoryPath,
                    LatentDemandQuantity = latentDemand,
                    OpeningInventoryQuantity = openingInventory,
                    ReplenishmentQuantity = replenishment,
                    AvailableInventoryQuantity = availableInventory,
                    RealizedSalesQuantity = realizedSales,
                    LostSalesQuantity = lostSales,
                    ClosingInventoryQuantity = closingInventory,
                    BaseUnitPrice = item.BasePrice,
                    UnitPrice = unitPrice,
                    IsPromotion = promotion,
                    Revenue = revenue,
                    CurrencyCode = item.CurrencyCode
                });
            }
        }

        return new SyntheticDemandSimulationDatasetV2
        {
            DatasetId = Guid.NewGuid().ToString("N"),
            DatasetType = "SyntheticDemandInventorySimulation",
            SchemaVersion = 2,
            IsSynthetic = true,
            Provenance = "Generated by Pazora.ResearchCatalog.SyntheticDemandSimulationGeneratorV2; no retailer sales or historical inventory were supplied.",
            Warning = "SYNTHETIC SCENARIO ONLY. Demand, inventory, replenishment, promotions and sales are simulated assumptions, not observed retailer activity or historical facts.",
            SourceSnapshotId = snapshot.SnapshotId,
            RandomSeed = randomSeed,
            RandomAlgorithm = "FNV-1a32 + SplitMix64-v1",
            FromDate = fromDate,
            ToDate = toDate,
            GeneratedAtUtc = _timeProvider.GetUtcNow(),
            Parameters = options,
            Records = records
        };
    }

    private static void Validate(
        PublicCatalogSnapshot snapshot,
        DateOnly fromDate,
        DateOnly toDate,
        SyntheticDemandSimulationOptions options)
    {
        if (string.IsNullOrWhiteSpace(snapshot.SnapshotId))
            throw new ArgumentException("A source snapshot ID is required.", nameof(snapshot));
        if (snapshot.Products.Count == 0)
            throw new ArgumentException("The source snapshot contains no products.", nameof(snapshot));
        if (toDate < fromDate)
            throw new ArgumentException("ToDate must be on or after FromDate.");
        if (toDate.DayNumber - fromDate.DayNumber + 1 > MaximumDateRangeDays)
            throw new ArgumentException($"Synthetic generation is limited to {MaximumDateRangeDays} inclusive days.");
        if (options.BaselineDailyDemand < 0 || !double.IsFinite(options.BaselineDailyDemand))
            throw new ArgumentOutOfRangeException(nameof(options.BaselineDailyDemand));
        if (options.InitialInventoryUnits < 0 || options.DailyReplenishmentUnits < 0 ||
            options.MaximumInventoryUnits < 0 || options.InitialInventoryUnits > options.MaximumInventoryUnits)
            throw new ArgumentException("Inventory settings must be nonnegative and initial inventory cannot exceed maximum inventory.");
        if (!double.IsFinite(options.AnnualTrendRate) || options.AnnualTrendRate < -1)
            throw new ArgumentOutOfRangeException(nameof(options.AnnualTrendRate));
        if (!double.IsFinite(options.AnnualSeasonalityAmplitude) ||
            options.AnnualSeasonalityAmplitude is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(options.AnnualSeasonalityAmplitude));
        if (options.WeekdayMultipliers.Count != 7 ||
            options.WeekdayMultipliers.Any(value => !double.IsFinite(value) || value < 0))
            throw new ArgumentException("Exactly seven nonnegative weekday multipliers are required (Sunday through Saturday).");
        if (options.PromotionProbabilityPerDay is < 0 or > 1 ||
            !double.IsFinite(options.PromotionProbabilityPerDay))
            throw new ArgumentOutOfRangeException(nameof(options.PromotionProbabilityPerDay));
        if (options.PromotionDiscountRate is < 0 or >= 1 ||
            !double.IsFinite(options.PromotionDiscountRate))
            throw new ArgumentOutOfRangeException(nameof(options.PromotionDiscountRate));
        if (options.PromotionPriceElasticity < 0 || !double.IsFinite(options.PromotionPriceElasticity))
            throw new ArgumentOutOfRangeException(nameof(options.PromotionPriceElasticity));
        if (options.ProductDemandMultipliers.Any(pair =>
                string.IsNullOrWhiteSpace(pair.Key) || pair.Value < 0 || !double.IsFinite(pair.Value)))
            throw new ArgumentException("Product demand multipliers require non-empty product IDs and finite nonnegative values.");
        if (options.CategoryDemandMultipliers.Any(pair =>
                string.IsNullOrWhiteSpace(pair.Key) || pair.Value < 0 || !double.IsFinite(pair.Value)))
            throw new ArgumentException("Category demand multipliers require non-empty categories and finite nonnegative values.");

        var maximumProductMultiplier = Math.Max(1d, options.ProductDemandMultipliers.Values.DefaultIfEmpty(1d).Max());
        var maximumCategoryMultiplier = Math.Max(1d, options.CategoryDemandMultipliers.Values.DefaultIfEmpty(1d).Max());
        var maximumWeekdayMultiplier = options.WeekdayMultipliers.Max();
        var maximumTrendMultiplier = 1d + Math.Max(0d, options.AnnualTrendRate) *
            (MaximumDateRangeDays - 1) / 365d;
        var maximumSeasonalMultiplier = 1d + options.AnnualSeasonalityAmplitude;
        var maximumPromotionMultiplier = options.PromotionProbabilityPerDay > 0
            ? Math.Pow(1d - options.PromotionDiscountRate, -options.PromotionPriceElasticity)
            : 1d;
        var maximumMeanDemand = options.BaselineDailyDemand * maximumProductMultiplier *
            maximumCategoryMultiplier * maximumWeekdayMultiplier * maximumTrendMultiplier *
            maximumSeasonalMultiplier * maximumPromotionMultiplier;
        if (!double.IsFinite(maximumMeanDemand) || maximumMeanDemand > 100)
            throw new ArgumentException("The configured maximum expected demand exceeds the supported Poisson limit of 100 units per item/day.");
        var count = checked(snapshot.Products.Sum(product => Math.Max(1, product.Variants.Count)) *
                            (toDate.DayNumber - fromDate.DayNumber + 1));
        if (count > MaximumGeneratedRecords)
            throw new ArgumentException($"Generation would create {count} records; the limit is {MaximumGeneratedRecords}.");
    }

    private static int SamplePoisson(ref StableRandom random, double mean)
    {
        if (mean <= 0)
            return 0;
        if (mean > 100)
            throw new ArgumentOutOfRangeException(nameof(mean), "Configured demand mean cannot exceed 100 units per day.");

        var threshold = Math.Exp(-mean);
        var product = 1d;
        var count = 0;
        do
        {
            count++;
            product *= random.NextDouble();
        } while (product > threshold);

        return count - 1;
    }

    private struct StableRandom
    {
        private ulong _state;

        public StableRandom(int seed) => _state = unchecked((ulong)(long)seed);

        public double NextDouble()
        {
            unchecked
            {
                var value = _state += 0x9E3779B97F4A7C15UL;
                value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
                value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
                value ^= value >> 31;
                return (value >> 11) * (1d / 9007199254740992d);
            }
        }
    }

    private static int CreateStableSeed(int seed, SimulationItem item)
    {
        unchecked
        {
            uint hash = 2166136261;
            var identity = $"{seed}|{item.ProductId}|{item.VariantId ?? "<product>"}";
            foreach (var value in Encoding.UTF8.GetBytes(identity))
            {
                hash ^= value;
                hash *= 16777619;
            }
            return (int)hash;
        }
    }

    private sealed record SimulationItem(
        string ProductId,
        string? VariantId,
        string ProductName,
        string? VariantName,
        string CategoryPath,
        decimal BasePrice,
        string CurrencyCode);
}
