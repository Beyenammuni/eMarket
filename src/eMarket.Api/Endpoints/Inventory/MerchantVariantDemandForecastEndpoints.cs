using eMarket.Api.Common.Authorization;
using eMarket.Application.AI.DecisionEngine;
using eMarket.Application.Common.Constants;
using eMarket.Application.Common.Interfaces;

namespace eMarket.Api.Endpoints.Inventory;

public static class MerchantVariantDemandForecastEndpoints
{
    public static IEndpointRouteBuilder MapMerchantVariantDemandForecastEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/seller/ai/variant-demand-forecast", async (
            Guid businessId,
            Guid branchId,
            int? lookbackDays,
            ICurrentUser currentUser,
            MerchantVariantDemandForecastService service,
            CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();

            try
            {
                var report = await service.ForecastAsync(
                    businessId, branchId, lookbackDays ?? 28, ct);
                return Results.Ok(report);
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
        .WithName("GetMerchantVariantDemandForecast")
        .WithTags("Seller AI", "Inventory Planning");

        return app;
    }
}
