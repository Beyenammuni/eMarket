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
                    var productsWithVariants = products
                        .Where(product => product.Variants.Count > 0)
                        .Select(product => product.Id)
                        .ToHashSet();

                    // Sales and current price facts are product-level, not variant-level.
                    // Exclude variant lots and base lots for products that have variants.
                    var variantLotsExcluded = allExpiringLots.Count(x =>
                        x.VariantId.HasValue || productsWithVariants.Contains(x.ProductId));
                    var lots = allExpiringLots
                        .Where(x => !x.VariantId.HasValue && !productsWithVariants.Contains(x.ProductId))
                        .ToArray();

                    var candidates = lots
                        .Where(lot => productsById.ContainsKey(lot.ProductId))
                        .Select(lot =>
                        {
                            var product = productsById[lot.ProductId];
                            var sales = salesByProduct.GetValueOrDefault(lot.ProductId.Value);
                            return new MerchantExpiryLotCandidate(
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
                                sales?.UnitsLast30Days ?? 0);
                        })
                        .ToArray();

                    var opportunities = MerchantExpiryWasteOpportunityBuilder.Build(
                        candidates, asOfDate, expiryHorizon, marginFloor);

                    return Results.Ok(new
                    {
                        BusinessId = businessId,
                        BranchId = branchId,
                        AsOfUtc = asOfUtc,
                        MaximumExpiryHorizonDays = expiryHorizon,
                        MinimumMarginPercent = marginFloor,
                        Method = "30-day observed sales rate with FEFO lot allocation; expected sell-through through the expiry date; lot-specific cost-backed markdown ceiling.",
                        IsExpiryAware = true,
                        IsMeasuredWasteReduction = false,
                        IsDiscountOptimized = false,
                        VariantLotsExcluded = variantLotsExcluded,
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
