using eMarket.Api.Common.Authorization;
using eMarket.Application.AI.DecisionEngine;
using eMarket.Application.Common.Constants;
using eMarket.Application.Common.Interfaces;

namespace eMarket.Api.Endpoints.Inventory;

public static class MerchantReplenishmentEndpoints
{
    public static IEndpointRouteBuilder MapMerchantReplenishmentEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/seller/ai/replenishment", async (
            Guid businessId,
            Guid branchId,
            int? serviceLevelPercent,
            int? lookbackDays,
            ICurrentUser currentUser,
            MerchantReplenishmentPlanningService planner,
            CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();

            try
            {
                var result = await planner.PlanAsync(
                    businessId, branchId, serviceLevelPercent ?? 95, lookbackDays ?? 28, ct);
                return Results.Ok(new
                {
                    RecommendationOnly = true,
                    PurchaseOrderCreated = false,
                    InventoryMutated = false,
                    Message = "Recommendations are advisory. You may select one eligible supplier per product and explicitly confirm submission; supplier acceptance and goods receipt remain separate steps.",
                    Plan = result
                });
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Forbid();
            }
            catch (KeyNotFoundException ex)
            {
                return Results.NotFound(new { Error = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { Error = ex.Message });
            }
        })
        .RequireAuthorization()
        .RequireSellerPlanFeature(SellerPlanFeatureCodes.AI.DemandForecasting)
        .WithName("GetMerchantReplenishmentPlan")
        .WithTags("Seller AI", "Inventory Planning");

        app.MapPost("/api/seller/ai/replenishment/purchase-orders", async (
            Guid businessId,
            CreateReplenishmentPurchaseOrdersRequest request,
            MerchantReplenishmentPlanningService planner,
            CancellationToken ct) =>
        {
            if (businessId == Guid.Empty || businessId != request.BusinessId ||
                request.BranchId == Guid.Empty ||
                request.SelectedOrders is null || request.SelectedOrders.Count is < 1 or > 20)
                return Results.BadRequest(new { Error = "A valid business, branch, and between one and twenty selected recommendations are required." });

            try
            {
                var orders = await planner.CreatePurchaseOrdersAsync(
                    request.BusinessId,
                    request.BranchId,
                    request.ServiceLevelPercent ?? 95,
                    request.LookbackDays ?? 28,
                    request.SelectedOrders,
                    ct);

                return Results.Ok(new
                {
                    CreatedCount = orders.Count,
                    PurchaseOrders = orders.Select(x => new
                    {
                        x.Id,
                        ProductId = x.ProductId.Value,
                        SupplierBusinessId = x.SupplierBusinessId.Value,
                        x.OrderedUnits,
                        x.UnitPriceSnapshot,
                        x.Currency,
                        x.OrderedAmount,
                        Status = x.Status.ToString()
                    }),
                    Message = "Purchase orders were submitted to the selected suppliers after your confirmation. Supplier acceptance is still required; no inventory was changed."
                });
            }
            catch (UnauthorizedAccessException)
            {
                return Results.Forbid();
            }
            catch (KeyNotFoundException ex)
            {
                return Results.NotFound(new { Error = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { Error = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { Error = ex.Message });
            }
        })
        .RequireAuthorization()
        .RequireSellerPlanFeature(SellerPlanFeatureCodes.AI.DemandForecasting)
        .WithName("CreatePurchaseOrdersFromReplenishment")
        .WithTags("Seller AI", "Inventory Planning");

        return app;
    }
}

public sealed record CreateReplenishmentPurchaseOrdersRequest(
    Guid BusinessId,
    Guid BranchId,
    IReadOnlyList<SelectedReplenishmentOrder> SelectedOrders,
    int? ServiceLevelPercent = null,
    int? LookbackDays = null);
