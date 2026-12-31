using eMarket.Api.Common;
using eMarket.Application.AI.Merchant;
using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Businesses;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Reports;

public static class GetMerchantSurplusOpportunitiesEndpoint
{
    public static IEndpointRouteBuilder MapGetMerchantSurplusOpportunitiesEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapGet(
            "/api/seller/inventory/surplus-opportunities",
            async (
                Guid businessId,
                Guid? branchId,
                ICurrentUser currentUser,
                IBusinessAuthorization businessAuthorization,
                IMerchantAnalyticsRepository analyticsRepository,
                CancellationToken cancellationToken) =>
            {
                if (currentUser.UserId is null || !currentUser.IsAuthenticated)
                    return ApiResults.Unauthorized();

                if (businessId == Guid.Empty)
                    return Results.BadRequest(new { Error = "A valid businessId is required." });

                var businessScope = BusinessId.Create(businessId);
                var hasPermission = await businessAuthorization.HasPermissionAsync(
                    businessScope,
                    Permissions.Business.View,
                    cancellationToken);

                if (!hasPermission)
                    return ApiResults.Forbidden();

                var asOfUtc = DateTime.UtcNow;

                try
                {
                    var signals = await analyticsRepository.GetProductSignalsAsync(
                        businessId,
                        branchId,
                        asOfUtc,
                        cancellationToken);

                    var opportunities = MerchantSurplusOpportunityBuilder.Build(signals);

                    return Results.Ok(new
                    {
                        BusinessId = businessId,
                        BranchId = branchId,
                        AsOfUtc = asOfUtc,
                        Method = "30-day observed sales rate; 14-day planning horizon; 30-day minimum stock cover.",
                        InventoryBasis = "Verified, unblocked, unexpired inventory lots only; untracked aggregate stock is excluded.",
                        ExcludedUntrackedStockUnits = signals.Sum(signal => signal.ExcludedUntrackedStockUnits),
                        ProductsWithExcludedUntrackedStock = signals.Count(signal => signal.ExcludedUntrackedStockUnits > 0),
                        LotInventoryMismatchUnits = signals.Sum(signal => signal.LotInventoryMismatchUnits),
                        IsExpiryAware = false,
                        IsMeasuredWasteReduction = false,
                        Opportunities = opportunities
                    });
                }
                catch (MerchantBranchScopeException)
                {
                    return Results.BadRequest(new
                    {
                        Error = "The selected branch is not available for this business."
                    });
                }
            })
            .RequireAuthorization()
            .WithName("GetMerchantSurplusOpportunities")
            .WithTags("Seller Inventory");


        app.MapGet(
            "/api/seller/inventory/expiry-waste-opportunities",
            async (
                Guid businessId,
                Guid branchId,
                decimal? minimumMarginPercent,
                int? maximumExpiryHorizonDays,
                ICurrentUser currentUser,
                IBusinessAuthorization businessAuthorization,
                IBusinessDbContext db,
                IMerchantAnalyticsRepository analyticsRepository,
                CancellationToken cancellationToken) =>
            {
                if (currentUser.UserId is null || !currentUser.IsAuthenticated)
                    return ApiResults.Unauthorized();
                if (businessId == Guid.Empty || branchId == Guid.Empty)
                    return Results.BadRequest(new { Error = "Valid businessId and branchId are required." });

                var marginFloor = minimumMarginPercent ?? 0m;
                var expiryHorizon = maximumExpiryHorizonDays ?? 30;
                if (marginFloor is < 0m or >= 100m || expiryHorizon is < 1 or > 90)
                    return Results.BadRequest(new { Error = "Minimum gross margin must be 0–less than 100% and expiry horizon must be 1–90 days." });

                var businessScope = BusinessId.Create(businessId);
                if (!await businessAuthorization.HasPermissionAsync(
                    businessScope, Permissions.Products.ManageStock, cancellationToken))
                    return ApiResults.Forbidden();

                var branch = await db.Branches.AsNoTracking().FirstOrDefaultAsync(x =>
                    x.Id.Value == branchId && x.BusinessId == businessScope && x.IsActive,
                    cancellationToken);
                if (branch is null)
                    return Results.BadRequest(new { Error = "The selected branch is not active or does not belong to this business." });

                var asOfUtc = DateTime.UtcNow;
                var asOfDate = DateOnly.FromDateTime(asOfUtc);
                try
                {
                    var signals = await analyticsRepository.GetProductSignalsAsync(
                        businessId, branchId, asOfUtc, cancellationToken);
                    var salesByProduct = signals.ToDictionary(item => item.ProductId);
                    var allExpiringLots = await db.InventoryLots.AsNoTracking()
                        .Where(x => x.BranchId == branch.Id && x.ExpiryDate.HasValue)
                        .ToListAsync(cancellationToken);
                    var productIds = allExpiringLots.Select(x => x.ProductId).Distinct().ToArray();
                    var products = await db.Products.AsNoTracking()
                        .Include(x => x.Variants)
                        .Where(x => x.BusinessId == businessScope && productIds.Contains(x.Id))
                        .ToListAsync(cancellationToken);
                    var productsById = products.ToDictionary(x => x.Id);
                    var variantsById = products.SelectMany(x => x.Variants)
                        .ToDictionary(x => x.Id);
                    var productsWithVariants = products
                        .Where(product => product.Variants.Count > 0)
                        .Select(product => product.Id)
                        .ToHashSet();

                    // Variant demand is accepted only when all 30 calendar days are
                    // represented by complete observations backed by reconciled closeouts.
                    var variantWindowStart = asOfDate.AddDays(-30);
                    var variantSalesRows = await db.MerchantDailySalesObservations.AsNoTracking()
                        .Where(sales => sales.BusinessId == businessId &&
                            sales.BranchId == branchId &&
                            sales.VariantId.HasValue &&
                            sales.BusinessDate >= variantWindowStart &&
                            sales.BusinessDate < asOfDate &&
                            sales.IsComplete &&
                            sales.CloseoutId.HasValue &&
                            db.MerchantDailyCloseouts.Any(closeout =>
                                closeout.Id == sales.CloseoutId.Value &&
                                closeout.BusinessId == sales.BusinessId &&
                                closeout.BranchId == sales.BranchId &&
                                closeout.BusinessDate == sales.BusinessDate &&
                                closeout.ReconciliationStatus == "Reconciled"))
                        .Select(sales => new
                        {
                            VariantId = sales.VariantId!.Value,
                            sales.BusinessDate,
                            sales.UnitsSold
                        })
                        .ToListAsync(cancellationToken);
                    var completeVariantSalesById = variantSalesRows
                        .GroupBy(x => x.VariantId)
                        .Where(group => group.Select(x => x.BusinessDate).Distinct().Count() == 30)
                        .ToDictionary(group => group.Key, group => group.Sum(x => x.UnitsSold));

                    // Base product lots remain excluded when a product has variants.
                    // Variant lots are now evaluated independently using that variant's
                    // own complete sales window and current variant price.
                    var baseLotsExcludedForVariantProducts = allExpiringLots.Count(x =>
                        !x.VariantId.HasValue && productsWithVariants.Contains(x.ProductId));
                    var variantLots = allExpiringLots
                        .Where(x => x.VariantId.HasValue && variantsById.ContainsKey(x.VariantId.Value))
                        .ToArray();
                    var variantLotsExcluded = allExpiringLots.Count(x =>
                        x.VariantId.HasValue && !variantsById.ContainsKey(x.VariantId.Value));

                    var candidates = new List<MerchantExpiryLotCandidate>();
                    foreach (var lot in allExpiringLots.Where(x =>
                        !x.VariantId.HasValue && !productsWithVariants.Contains(x.ProductId)))
                    {
                        if (!productsById.TryGetValue(lot.ProductId, out var product))
                            continue;
                        var sales = salesByProduct.GetValueOrDefault(lot.ProductId.Value);
                        candidates.Add(new MerchantExpiryLotCandidate(
                            lot.Id,
                            lot.ProductId.Value,
                            product.Name.Value,
                            lot.LotCode,
                            lot.ReceivedAtUtc,
                            lot.ExpiryDate,
                            lot.AvailableQuantity,
                            lot.IsBlocked,
                            lot.StorageVerifiedAtUtc.HasValue,
                            lot.UnitCost,
                            lot.CostCurrency,
                            product.Price.Amount,
                            product.Price.Currency.ToString(),
                            sales?.UnitsLast30Days ?? 0));
                    }

                    foreach (var lot in variantLots)
                    {
                        var product = productsById[lot.ProductId];
                        var variant = variantsById[lot.VariantId!.Value];
                        var hasCompleteSalesWindow = completeVariantSalesById.TryGetValue(
                            variant.Id, out var variantUnitsLast30Days);
                        candidates.Add(new MerchantExpiryLotCandidate(
                            lot.Id,
                            lot.ProductId.Value,
                            $"{product.Name.Value} — {variant.Name}",
                            lot.LotCode,
                            lot.ReceivedAtUtc,
                            lot.ExpiryDate,
                            lot.AvailableQuantity,
                            lot.IsBlocked,
                            lot.StorageVerifiedAtUtc.HasValue,
                            lot.UnitCost,
                            lot.CostCurrency,
                            variant.Price,
                            product.Price.Currency.ToString(),
                            hasCompleteSalesWindow ? variantUnitsLast30Days : 0,
                            variant.Id,
                            variant.IsActive,
                            hasCompleteSalesWindow));
                    }

                    var opportunities = MerchantExpiryWasteOpportunityBuilder.Build(
                        candidates, asOfDate, expiryHorizon, marginFloor);

                    return Results.Ok(new
                    {
                        BusinessId = businessId,
                        BranchId = branchId,
                        AsOfUtc = asOfUtc,
                        MaximumExpiryHorizonDays = expiryHorizon,
                        MinimumMarginPercent = marginFloor,
                        Method = "Product lots use the existing observed sales signal; variant lots require 30 complete reconciled daily observations per variant. FEFO allocation and cost-backed markdown ceiling are evaluated independently by product/variant.",
                        IsExpiryAware = true,
                        IsMeasuredWasteReduction = false,
                        IsDiscountOptimized = false,
                        IsVariantAware = true,
                        VariantLotsAnalyzed = variantLots.Length,
                        VariantLotsExcluded = variantLotsExcluded,
                        BaseProductLotsExcludedForVariantProducts = baseLotsExcludedForVariantProducts,
                        VariantLotsWithoutCompleteSalesHistory = variantLots.Count(lot => !completeVariantSalesById.ContainsKey(lot.VariantId!.Value)),
                        Opportunities = opportunities
                    });
                }
                catch (MerchantBranchScopeException)
                {
                    return Results.BadRequest(new { Error = "The selected branch is not available for this business." });
                }
            })
            .RequireAuthorization()
            .WithName("GetMerchantExpiryWasteOpportunities")
            .WithTags("Seller Inventory");

        return app;
    }
}
