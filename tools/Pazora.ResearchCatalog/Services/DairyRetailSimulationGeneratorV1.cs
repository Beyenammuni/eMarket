using System.Text;
using Pazora.ResearchCatalog.Models;

namespace Pazora.ResearchCatalog.Services;

/// <summary>
/// Generates explicitly synthetic dairy retail scenarios with supplier lead times,
/// lot-level inventory, FEFO sales, markdowns and expiry waste.
/// ExpiryDate is the last sellable day.
/// </summary>
public sealed class DairyRetailSimulationGeneratorV1(TimeProvider? timeProvider = null)
{
    private const int MaximumDateRangeDays = 366;
    private const int MaximumGeneratedRecords = 1_000_000;
    private const int MaximumGeneratedLotMovements = 1_000_000;

    private readonly TimeProvider _timeProvider =
        timeProvider ?? TimeProvider.System;

    public DairyRetailSimulationDatasetV1 Generate(
        PublicCatalogSnapshot snapshot,
        IReadOnlyList<DairyProductProfile> profiles,
        DairyRetailSimulationOptions options)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(profiles);
        ArgumentNullException.ThrowIfNull(options);

        Validate(snapshot, profiles, options);

        var dailyRecords = new List<DairyDailyRecordV1>();
        var purchaseOrders = new List<DairyPurchaseOrderRecordV1>();
        var lots = new List<DairyLotRecordV1>();
        var movements = new List<DairyLotMovementRecordV1>();

        foreach (var profile in profiles)
        {
            var random = new StableRandom(CreateStableSeed(
                options.RandomSeed,
                profile.ExternalProductId,
                profile.ExternalVariantId));

            var productLots = new List<LotState>();
            var productOrders = new List<DairyPurchaseOrderRecordV1>();
            var closingInventory = profile.InitialInventoryUnits;
            var orderSequence = 0;

            if (profile.InitialInventoryUnits > 0)
            {
                var initialReceivedDate = options.FromDate.AddDays(-1);
                var initialLot = new DairyLotRecordV1
                {
                    LotId = $"{profile.ExternalVariantId}-INITIAL",
                    ExternalProductId = profile.ExternalProductId,
                    ExternalVariantId = profile.ExternalVariantId,
                    ReceivedDate = initialReceivedDate,
                    ExpiryDate = initialReceivedDate.AddDays(
                        profile.AssumedShelfLifeDays - 1),
                    ReceivedQuantity = profile.InitialInventoryUnits
                };

                lots.Add(initialLot);
                productLots.Add(new LotState(
                    initialLot,
                    profile.InitialInventoryUnits));
            }

            var dayCount =
                options.ToDate.DayNumber - options.FromDate.DayNumber + 1;

            for (var offset = 0; offset < dayCount; offset++)
            {
                var date = options.FromDate.AddDays(offset);
                var openingInventory = closingInventory;
                var receivedToday = 0;
                var expiredToday = 0;

                // Receive purchase orders arriving today.
                foreach (var order in productOrders.Where(
                             order => order.ActualArrivalDate == date))
                {
                    if (order.ReceivedQuantity <= 0)
                        continue;

                    receivedToday = checked(
                        receivedToday + order.ReceivedQuantity);

                    var lot = new DairyLotRecordV1
                    {
                        LotId = $"{order.PurchaseOrderId}-LOT",
                        ExternalProductId = profile.ExternalProductId,
                        ExternalVariantId = profile.ExternalVariantId,
                        ReceivedDate = date,
                        ExpiryDate = date.AddDays(
                            profile.AssumedShelfLifeDays - 1),
                        ReceivedQuantity = order.ReceivedQuantity
                    };

                    lots.Add(lot);
                    productLots.Add(new LotState(lot));
                }

                // Expire stock only after its final sellable day has passed.
                foreach (var lot in productLots)
                {
                    if (lot.ClosingQuantity <= 0 || lot.ExpiryDate >= date)
                        continue;

                    expiredToday = checked(
                        expiredToday + lot.ClosingQuantity);

                    lot.ExpiredToday = lot.ClosingQuantity;
                    lot.ClosingQuantity = 0;
                }

                var availableInventory = productLots.Sum(
                    lot => lot.ClosingQuantity);

                // Demand uses a deterministic linear annual trend and
                // sinusoidal day-of-year seasonality.
                var trendMultiplier =
                    1d + options.AnnualTrendRate * offset / 365d;

                var seasonalMultiplier =
                    1d + options.AnnualSeasonalityAmplitude *
                    Math.Sin(2d * Math.PI * (date.DayOfYear - 1) / 365d);

                var meanDemand =
                    profile.BaselineDailyDemand *
                    trendMultiplier *
                    seasonalMultiplier;

                var latentDemand = SamplePoisson(ref random, meanDemand);
                var remainingDemand = latentDemand;
                var realizedSales = 0;
                var markdownSales = 0;
                var revenue = 0m;
                var appliedMarkdownRate = 0m;

                // FEFO: earliest expiry first, then earliest receipt,
                // then stable lot ID.
                foreach (var lot in productLots
                             .Where(lot => lot.ClosingQuantity > 0 &&
                                           lot.ExpiryDate >= date)
                             .OrderBy(lot => lot.ExpiryDate)
                             .ThenBy(lot => lot.ReceivedDate)
                             .ThenBy(lot => lot.LotId, StringComparer.Ordinal))
                {
                    if (remainingDemand <= 0)
                        break;

                    var quantitySold = Math.Min(
                        remainingDemand,
                        lot.ClosingQuantity);

                    if (quantitySold <= 0)
                        continue;

                    var remainingShelfLifeDays =
                        lot.ExpiryDate.DayNumber - date.DayNumber + 1;

                    var remainingShelfLifeRatio =
                        (double)remainingShelfLifeDays /
                        profile.AssumedShelfLifeDays;

                    var isMarkdown =
                        remainingShelfLifeRatio <=
                        options.MarkdownStartRemainingShelfLifeRatio;

                    var markdownRate = isMarkdown
                        ? options.MaximumMarkdownRate
                        : 0m;

                    var unitPrice = profile.BaseUnitPrice *
                        (1m - markdownRate);

                    revenue += quantitySold * unitPrice;
                    realizedSales = checked(realizedSales + quantitySold);
                    remainingDemand -= quantitySold;
                    lot.ClosingQuantity -= quantitySold;

                    if (isMarkdown)
                    {
                        markdownSales = checked(
                            markdownSales + quantitySold);
                        lot.MarkdownSoldToday = checked(
                            lot.MarkdownSoldToday + quantitySold);
                        appliedMarkdownRate = Math.Max(
                            appliedMarkdownRate,
                            markdownRate);
                    }
                    else
                    {
                        lot.SoldToday = checked(
                            lot.SoldToday + quantitySold);
                    }
                }

                revenue = decimal.Round(
                    revenue, 2, MidpointRounding.AwayFromZero);

                closingInventory = productLots.Sum(
                    lot => lot.ClosingQuantity);

                var lostSales = latentDemand - realizedSales;

                dailyRecords.Add(new DairyDailyRecordV1
                {
                    Date = date,
                    ExternalProductId = profile.ExternalProductId,
                    ExternalVariantId = profile.ExternalVariantId,
                    LatentDemandQuantity = latentDemand,
                    OpeningInventoryQuantity = openingInventory,
                    ReceivedQuantity = receivedToday,
                    AvailableInventoryQuantity = availableInventory,
                    RealizedSalesQuantity = realizedSales,
                    LostSalesQuantity = lostSales,
                    ClosingInventoryQuantity = closingInventory,
                    MarkdownSalesQuantity = markdownSales,
                    MarkdownRate = appliedMarkdownRate,
                    Revenue = revenue,
                    ExpiredWasteQuantity = expiredToday
                });

                // Record lot movements after expiry and sales have been applied.
                foreach (var lot in productLots)
                {
                    if (movements.Count >= MaximumGeneratedLotMovements)
                    {
                        throw new InvalidOperationException(
                            $"Generation exceeded the maximum of " +
                            $"{MaximumGeneratedLotMovements} lot movement records.");
                    }

                    movements.Add(new DairyLotMovementRecordV1
                    {
                        Date = date,
                        LotId = lot.LotId,
                        OpeningLotQuantity = lot.OpeningQuantity,
                        ReceivedQuantity = lot.ReceivedDate == date
                            ? lot.ReceivedQuantity
                            : 0,
                        SoldQuantity = lot.SoldToday,
                        MarkdownSoldQuantity = lot.MarkdownSoldToday,
                        ExpiredQuantity = lot.ExpiredToday,
                        ClosingLotQuantity = lot.ClosingQuantity
                    });

                    lot.OpeningQuantity = lot.ClosingQuantity;
                    lot.SoldToday = 0;
                    lot.MarkdownSoldToday = 0;
                    lot.ExpiredToday = 0;
                }

                // Inventory position includes on-hand stock and outstanding
                // orders that are expected to arrive after today.
                var outstandingQuantity = productOrders
                    .Where(order => order.ActualArrivalDate > date)
                    .Sum(order => order.OrderedQuantity);

                var inventoryPosition = checked(
                    closingInventory + outstandingQuantity);

                if (inventoryPosition <= profile.ReorderPointUnits)
                {
                    var requiredQuantity = Math.Max(
                        profile.TargetOrderQuantity - inventoryPosition,
                        profile.MinimumOrderQuantity);

                    var orderQuantity = RoundUpToMultiple(
                        requiredQuantity,
                        profile.OrderMultiple);

                    orderSequence++;

                    var expectedArrival = date.AddDays(
                        profile.SupplierLeadTimeDays);

                    var actualArrival = expectedArrival.AddDays(
                        options.SupplierArrivalDelayDays);

                    var order = new DairyPurchaseOrderRecordV1
                    {
                        PurchaseOrderId =
                            $"{profile.ExternalVariantId}-PO-{orderSequence:D4}",
                        ExternalProductId = profile.ExternalProductId,
                        ExternalVariantId = profile.ExternalVariantId,
                        OrderDate = date,
                        ExpectedArrivalDate = expectedArrival,
                        ActualArrivalDate = actualArrival,
                        LeadTimeDays = profile.SupplierLeadTimeDays +
                            options.SupplierArrivalDelayDays,
                        OrderedQuantity = orderQuantity,
                        ReceivedQuantity = actualArrival <= options.ToDate
                            ? orderQuantity
                            : 0
                    };

                    purchaseOrders.Add(order);
                    productOrders.Add(order);
                }
            }
        }

        return new DairyRetailSimulationDatasetV1
        {
            DatasetId = Guid.NewGuid().ToString("N"),
            DatasetType = "DairyRetailSimulation",
            SchemaVersion = 1,
            IsSynthetic = true,
            Provenance =
                "Generated by Pazora.ResearchCatalog.DairyRetailSimulationGeneratorV1. " +
                "Catalog data supplies product identity and reference prices only. " +
                "Demand, inventory, supplier timing, shelf life, lots and sales are simulated.",
            Warning =
                "SYNTHETIC RESEARCH SCENARIO ONLY. This dataset is not observed retailer activity. " +
                "Shelf life and operational parameters are assumptions. ExpiryDate is the last sellable day.",
            SourceSnapshotId = snapshot.SnapshotId,
            FromDate = options.FromDate,
            ToDate = options.ToDate,
            GeneratedAtUtc = _timeProvider.GetUtcNow(),
            RandomAlgorithm = "FNV-1a32 + SplitMix64-v1",
            Parameters = options,
            Products = profiles,
            DailyRecords = dailyRecords,
            PurchaseOrders = purchaseOrders,
            Lots = lots,
            LotMovements = movements
        };
    }

    private static void Validate(
        PublicCatalogSnapshot snapshot,
        IReadOnlyList<DairyProductProfile> profiles,
        DairyRetailSimulationOptions options)
    {
        if (string.IsNullOrWhiteSpace(snapshot.SnapshotId))
            throw new ArgumentException("A source snapshot ID is required.");

        if (profiles.Count == 0)
            throw new ArgumentException(
                "At least one dairy product profile is required.");

        if (options.ToDate < options.FromDate)
            throw new ArgumentException(
                "ToDate must be on or after FromDate.");

        var dayCount =
            options.ToDate.DayNumber - options.FromDate.DayNumber + 1;

        if (dayCount > MaximumDateRangeDays)
            throw new ArgumentException(
                $"Generation is limited to {MaximumDateRangeDays} inclusive days.");

        if (options.AnnualTrendRate < -1 ||
            !double.IsFinite(options.AnnualTrendRate))
            throw new ArgumentOutOfRangeException(
                nameof(options.AnnualTrendRate));

        if (options.AnnualSeasonalityAmplitude is < 0 or > 1 ||
            !double.IsFinite(options.AnnualSeasonalityAmplitude))
            throw new ArgumentOutOfRangeException(
                nameof(options.AnnualSeasonalityAmplitude));

        if (options.SupplierArrivalDelayDays < 0)
            throw new ArgumentOutOfRangeException(
                nameof(options.SupplierArrivalDelayDays));

        if (options.MarkdownStartRemainingShelfLifeRatio is < 0 or > 1 ||
            !double.IsFinite(options.MarkdownStartRemainingShelfLifeRatio))
            throw new ArgumentOutOfRangeException(
                nameof(options.MarkdownStartRemainingShelfLifeRatio));

        if (options.MaximumMarkdownRate is < 0m or >= 1m)
            throw new ArgumentOutOfRangeException(
                nameof(options.MaximumMarkdownRate));

        var identities = new HashSet<string>(StringComparer.Ordinal);

        foreach (var profile in profiles)
        {
            if (string.IsNullOrWhiteSpace(profile.ExternalProductId) ||
                string.IsNullOrWhiteSpace(profile.ExternalVariantId))
                throw new ArgumentException(
                    "Product and variant IDs are required.");

            if (!identities.Add(
                    $"{profile.ExternalProductId}|{profile.ExternalVariantId}"))
                throw new ArgumentException(
                    "Duplicate product/variant profile.");

            var product = snapshot.Products.SingleOrDefault(
                item => item.ExternalId == profile.ExternalProductId)
                ?? throw new ArgumentException(
                    $"Product {profile.ExternalProductId} was not found in the snapshot.");

            var variant = product.Variants.SingleOrDefault(
                item => item.ExternalId == profile.ExternalVariantId)
                ?? throw new ArgumentException(
                    $"Variant {profile.ExternalVariantId} was not found in the product.");

            if (profile.BaseUnitPrice <= 0m ||
                profile.BaseUnitPrice != variant.Price ||
                !string.Equals(
                    profile.CurrencyCode,
                    variant.CurrencyCode,
                    StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException(
                    $"Profile price/currency does not match catalog variant {variant.ExternalId}.");

            if (profile.AssumedShelfLifeDays < 2 ||
                profile.BaselineDailyDemand < 0 ||
                !double.IsFinite(profile.BaselineDailyDemand) ||
                profile.BaselineDailyDemand > 100)
                throw new ArgumentException(
                    "Shelf life must be at least two days and demand must be finite between 0 and 100.");

            if (profile.InitialInventoryUnits < 0 ||
                profile.ReorderPointUnits < 0 ||
                profile.TargetOrderQuantity < 1 ||
                profile.SupplierLeadTimeDays < 1 ||
                profile.MinimumOrderQuantity < 1 ||
                profile.OrderMultiple < 1)
                throw new ArgumentException(
                    "Inventory and supplier profile values are invalid.");

            if (profile.Family is not DairyProductFamily.Milk and
                not DairyProductFamily.Yogurt and
                not DairyProductFamily.Ayran)
                throw new ArgumentException(
                    "Unsupported dairy product family.");

            var maximumTrendMultiplier =
                1d + Math.Max(0d, options.AnnualTrendRate) *
                (dayCount - 1) / 365d;

            var maximumSeasonalMultiplier =
                1d + options.AnnualSeasonalityAmplitude;

            var maximumExpectedDemand =
                profile.BaselineDailyDemand *
                maximumTrendMultiplier *
                maximumSeasonalMultiplier;

            if (!double.IsFinite(maximumExpectedDemand) ||
                maximumExpectedDemand > 100d)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(options),
                    $"Expected demand for product '{profile.ExternalProductId}' " +
                    "may exceed the supported Poisson mean of 100.");
            }
        }

        var recordCount = (long)profiles.Count * dayCount;

        if (recordCount > MaximumGeneratedRecords)
            throw new ArgumentException(
                $"Generation would create {recordCount} daily records; " +
                $"limit is {MaximumGeneratedRecords}.");
    }

    private static int RoundUpToMultiple(int quantity, int multiple)
    {
        var remainder = quantity % multiple;

        return remainder == 0
            ? quantity
            : checked(quantity + multiple - remainder);
    }

    private static int SamplePoisson(
        ref StableRandom random,
        double mean)
    {
        if (mean <= 0d)
            return 0;

        if (!double.IsFinite(mean) || mean > 100d)
            throw new ArgumentOutOfRangeException(nameof(mean));

        var threshold = Math.Exp(-mean);
        var product = 1d;
        var count = 0;

        do
        {
            count++;
            product *= random.NextDouble();
        }
        while (product > threshold);

        return count - 1;
    }

    private static int CreateStableSeed(
        int seed,
        string productId,
        string variantId)
    {
        unchecked
        {
            uint hash = 2166136261;
            var identity = $"{seed}|{productId}|{variantId}";

            foreach (var value in Encoding.UTF8.GetBytes(identity))
            {
                hash ^= value;
                hash *= 16777619;
            }

            return (int)hash;
        }
    }

    private sealed class LotState(
        DairyLotRecordV1 lot,
        int openingQuantity = 0)
    {
        public string LotId { get; } = lot.LotId;
        public DateOnly ReceivedDate { get; } = lot.ReceivedDate;
        public DateOnly ExpiryDate { get; } = lot.ExpiryDate;
        public int ReceivedQuantity { get; } = lot.ReceivedQuantity;
        public int OpeningQuantity { get; set; } = openingQuantity;
        public int ClosingQuantity { get; set; } = lot.ReceivedQuantity;
        public int SoldToday { get; set; }
        public int MarkdownSoldToday { get; set; }
        public int ExpiredToday { get; set; }
    }

    private struct StableRandom
    {
        private ulong _state;

        public StableRandom(int seed) =>
            _state = unchecked((ulong)(long)seed);

        public double NextDouble()
        {
            unchecked
            {
                var value = _state += 0x9E3779B97F4A7C15UL;
                value = (value ^ (value >> 30)) *
                    0xBF58476D1CE4E5B9UL;
                value = (value ^ (value >> 27)) *
                    0x94D049BB133111EBUL;
                value ^= value >> 31;

                return (value >> 11) *
                    (1d / 9007199254740992d);
            }
        }
    }
}
