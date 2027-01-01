using eMarket.Application.AI.Merchant;
using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.AI.DecisionEngine;

/// <summary>
/// Variant-level observed-sales forecast. It deliberately does not create replenishment
/// recommendations because supplier offers and purchase orders are product-scoped today.
/// </summary>
public sealed class MerchantVariantDemandForecastService(
    IBusinessDbContext db,
    ICurrentUser currentUser,
    IBusinessAuthorization authorization)
{
    public async Task<MerchantVariantDemandForecastReport> ForecastAsync(
        Guid businessId,
        Guid branchId,
        int lookbackDays = 28,
        CancellationToken cancellationToken = default)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            throw new UnauthorizedAccessException("Authentication is required.");
        if (businessId == Guid.Empty || branchId == Guid.Empty)
            throw new ArgumentException("A valid business and branch are required.");
        if (lookbackDays is < 14 or > 90)
            throw new ArgumentOutOfRangeException(nameof(lookbackDays), "Lookback must be between 14 and 90 complete calendar days.");

        var scopedBusinessId = BusinessId.Create(businessId);
        if (!await authorization.HasPermissionAsync(scopedBusinessId, Permissions.Products.ManageStock, cancellationToken))
            throw new UnauthorizedAccessException("You do not have permission to view variant demand for this business.");

        var scopedBranchId = BranchId.Create(branchId);
        var branchExists = await db.Branches.AsNoTracking().AnyAsync(
            x => x.Id == scopedBranchId && x.BusinessId == scopedBusinessId && x.IsActive,
            cancellationToken);
        if (!branchExists)
            throw new KeyNotFoundException("The selected branch is inactive or does not belong to this business.");

        var asOfUtc = DateTime.UtcNow;
        var asOfDate = DateOnly.FromDateTime(asOfUtc);
        var fromDate = asOfDate.AddDays(-lookbackDays);
        var fromUtc = fromDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var toUtc = asOfDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        var observations = await db.MerchantDailySalesObservations.AsNoTracking()
            .Where(x => x.BusinessId == businessId && x.BranchId == branchId &&
                x.VariantId != null && x.BusinessDate >= fromDate && x.BusinessDate < asOfDate &&
                x.IsComplete && x.CloseoutId != null &&
                db.MerchantDailyCloseouts.Any(closeout =>
                    closeout.Id == x.CloseoutId && closeout.BusinessId == businessId &&
                    closeout.BranchId == branchId && closeout.BusinessDate == x.BusinessDate &&
                    closeout.ReconciliationStatus == "Reconciled"))
            .Select(x => new
            {
                x.ProductId,
                VariantId = x.VariantId!.Value,
                x.BusinessDate,
                x.UnitsSold
            })
            .ToListAsync(cancellationToken);

        var variantIds = observations.Select(x => x.VariantId).Distinct().ToArray();
        var products = await db.Products.AsNoTracking()
            .Where(x => x.BusinessId == scopedBusinessId && !x.IsDeleted &&
                x.Variants.Any(variant => variantIds.Contains(variant.Id)))
            .Select(x => new
            {
                ProductId = x.Id.Value,
                ProductName = x.Name.Value,
                Variants = x.Variants.Where(variant => variantIds.Contains(variant.Id) && variant.IsActive)
                    .Select(variant => new
                    {
                        variant.Id,
                        variant.Name,
                        variant.Sku
                    }).ToList()
            })
            .ToListAsync(cancellationToken);

        var variantMetadata = products.SelectMany(product => product.Variants.Select(variant => new
        {
            VariantId = variant.Id,
            product.ProductId,
            product.ProductName,
            VariantName = variant.Name,
            variant.Sku
        })).ToDictionary(x => x.VariantId);

        var inventory = await db.BranchInventories.AsNoTracking()
            .Where(x => x.BranchId == scopedBranchId && x.VariantId != null)
            .Select(x => new
            {
                VariantId = x.VariantId!.Value,
                x.Quantity,
                x.ReservedQuantity
            })
            .ToListAsync(cancellationToken);
        var inventoryByVariant = inventory.GroupBy(x => x.VariantId)
            .ToDictionary(group => group.Key, group => new
            {
                OnHand = group.Sum(x => x.Quantity),
                Reserved = group.Sum(x => x.ReservedQuantity),
                Available = group.Sum(x => x.Quantity - x.ReservedQuantity)
            });

        var stockoutVariants = await db.MerchantUnfulfilledDemandEvents.AsNoTracking()
            .Where(x => x.BusinessId == businessId && x.BranchId == branchId &&
                x.VariantId != null && x.Reason == "OutOfStock" &&
                x.OccurredAtUtc >= fromUtc && x.OccurredAtUtc < toUtc &&
                x.UnavailableUnits > 0)
            .Select(x => x.VariantId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
        var stockoutSet = stockoutVariants.ToHashSet();
        var sampled = await db.MerchantInventoryAvailabilityObservations.AsNoTracking()
            .Where(x => x.BusinessId == businessId && x.BranchId == branchId &&
                x.VariantId != null && x.SellableUnits == 0 &&
                x.CapturedAtUtc >= fromUtc && x.CapturedAtUtc < toUtc)
            .Select(x => x.VariantId!.Value).Distinct().ToListAsync(cancellationToken);
        stockoutSet.UnionWith(sampled);

        var results = new List<MerchantVariantDemandForecast>();
        foreach (var group in observations.GroupBy(x => x.VariantId).OrderBy(x => x.Key))
        {
            if (!variantMetadata.TryGetValue(group.Key, out var metadata))
                continue;

            var daily = group.GroupBy(x => x.BusinessDate)
                .ToDictionary(day => day.Key, day => day.Sum(row => row.UnitsSold));
            var completeHistory = daily.Count == lookbackDays &&
                Enumerable.Range(0, lookbackDays).All(offset => daily.ContainsKey(fromDate.AddDays(offset)));

            var stock = inventoryByVariant.GetValueOrDefault(group.Key);
            if (!completeHistory)
            {
                results.Add(new MerchantVariantDemandForecast(
                    group.Key, metadata.ProductId, metadata.ProductName, metadata.VariantName, metadata.Sku,
                    daily.Count, lookbackDays, false, null, null, null,
                    stock?.OnHand ?? 0, stock?.Reserved ?? 0, stock?.Available ?? 0,
                    stockoutSet.Contains(group.Key), "InsufficientCompleteDailyHistory",
                    "Forecast withheld: every calendar day in the requested window must have a reconciled complete observation."));
                continue;
            }

            if (stockoutSet.Contains(group.Key))
            {
                results.Add(new MerchantVariantDemandForecast(
                    group.Key, metadata.ProductId, metadata.ProductName, metadata.VariantName, metadata.Sku,
                    daily.Count, lookbackDays, true, null, null, null,
                    stock?.OnHand ?? 0, stock?.Reserved ?? 0, stock?.Available ?? 0,
                    true, "ObservedSalesOnlyStockoutCensored",
                    "Forecast withheld because recorded unavailability may censor sales."));
                continue;
            }

            var dailyFacts = Enumerable.Range(0, lookbackDays)
                .Select(offset =>
                {
                    var date = fromDate.AddDays(offset);
                    return new MerchantProductDailySales(
                        group.Key,
                        $"{metadata.ProductName} / {metadata.VariantName}",
                        date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                        daily[date]);
                }).ToArray();

            var backtest = MerchantDemandBacktestEvaluator.Evaluate(
                dailyFacts, fromUtc, toUtc, trainingDays: 7, horizonDays: 7, stepDays: 7);
            var nextSevenDaySeasonalNaive = Enumerable.Range(lookbackDays - 7, 7)
                .Sum(offset => daily[fromDate.AddDays(offset)]);
            var recentDailyAverage = Enumerable.Range(lookbackDays - 7, 7)
                .Average(offset => (decimal)daily[fromDate.AddDays(offset)]);

            results.Add(new MerchantVariantDemandForecast(
                group.Key, metadata.ProductId, metadata.ProductName, metadata.VariantName, metadata.Sku,
                daily.Count, lookbackDays, true, nextSevenDaySeasonalNaive,
                Math.Round(recentDailyAverage, 2), backtest.Products.Single().SeasonalNaiveBaselineWapePercent,
                stock?.OnHand ?? 0, stock?.Reserved ?? 0, stock?.Available ?? 0,
                false, "ObservedSalesOnly",
                "Seven-day seasonal-naive baseline: repeats the last complete seven days. This is an observed-sales baseline, not a validated latent-demand forecast."));
        }

        return new MerchantVariantDemandForecastReport(
            businessId, branchId, asOfUtc, lookbackDays, results.Count,
            results.Count(x => x.HasCompleteHistory),
            results.Count(x => x.HasRecordedStockout),
            false,
            "Variant forecasts are isolated by VariantId. They are advisory observed-sales baselines only; variant-level supplier offers and purchase-order execution are not implemented.",
            results);
    }
}

public sealed record MerchantVariantDemandForecastReport(
    Guid BusinessId,
    Guid BranchId,
    DateTime AsOfUtc,
    int LookbackDays,
    int VariantsFound,
    int VariantsWithCompleteHistory,
    int StockoutCensoredVariants,
    bool CanCreatePurchaseOrders,
    string Limitation,
    IReadOnlyList<MerchantVariantDemandForecast> Variants);

public sealed record MerchantVariantDemandForecast(
    Guid VariantId,
    Guid ProductId,
    string ProductName,
    string VariantName,
    string? Sku,
    int ObservedDays,
    int RequiredDays,
    bool HasCompleteHistory,
    int? ForecastUnitsNext7Days,
    decimal? RecentAverageDailyUnits,
    decimal? BacktestWapePercent,
    int OnHandUnits,
    int ReservedUnits,
    int AvailableUnits,
    bool HasRecordedStockout,
    string Status,
    string Explanation);
