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
                    Message = "Advisory replenishment scenarios only. Review supplier terms and capacity before creating a purchase order.",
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

        return app;
    }
}
