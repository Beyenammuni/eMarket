using eMarket.Application.AI.Merchant;
using eMarket.Application.Common.Authorization;
using eMarket.Application.Common.Constants;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Businesses;

namespace eMarket.Api.Endpoints.Reports;

public static class GetMerchantDemandBacktestEndpoint
{
    public static IEndpointRouteBuilder MapGetMerchantDemandBacktestEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapGet(
            "/api/seller/ai/demand-backtest",
            async (
                Guid businessId,
                Guid? branchId,
                DateTime? fromUtc,
                DateTime? toUtc,
                ICurrentUser currentUser,
                IBusinessAuthorization businessAuthorization,
                ISellerPlanFeatureService featureService,
                IMerchantAnalyticsRepository analyticsRepository,
                CancellationToken cancellationToken) =>
            {
                if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                    return Results.Unauthorized();

                if (businessId == Guid.Empty)
                    return Results.BadRequest(new { Error = "A valid businessId is required." });

                var allowed = await businessAuthorization.HasPermissionAsync(
                    BusinessId.Create(businessId),
                    Permissions.Business.View,
                    cancellationToken);

                if (!allowed)
                    return Results.Forbid();

                var hasFeature = await featureService.HasFeatureAsync(
                    businessId,
                    SellerPlanFeatureCodes.AI.DemandForecasting,
                    cancellationToken);

                if (!hasFeature)
                    return Results.Json(
                        new { Error = "Demand backtesting requires an active Pazora Pro subscription." },
                        statusCode: StatusCodes.Status402PaymentRequired);

                var todayUtc = DateTime.UtcNow.Date;
                var end = toUtc ?? todayUtc;
                var start = fromUtc ?? end.AddDays(-90);

                if (start.Kind != DateTimeKind.Utc ||
                    end.Kind != DateTimeKind.Utc ||
                    start.TimeOfDay != TimeSpan.Zero ||
                    end.TimeOfDay != TimeSpan.Zero ||
                    start >= end ||
                    end > todayUtc ||
                    end - start > TimeSpan.FromDays(366) ||
                    (end - start).TotalDays < 14)
                {
                    return Results.BadRequest(new
                    {
                        Error = "Use UTC calendar-day boundaries, a past period of 14–366 days, and at least 7 training days plus a 7-day evaluation horizon."
                    });
                }

                try
                {
                    var dailySales = await analyticsRepository.GetProductDailySalesAsync(
                        businessId,
                        branchId,
                        start,
                        end,
                        cancellationToken);

                    var censored = (await analyticsRepository.GetCensoredProductsAsync(
                        businessId, branchId, start, end, cancellationToken)).ToHashSet();
                    var report = MerchantDemandBacktestEvaluator.Evaluate(
                        dailySales.Where(row => !censored.Contains(row.ProductId)).ToArray(),
                        start,
                        end,
                        trainingDays: 7,
                        horizonDays: 7,
                        stepDays: 7);

                    return Results.Ok(new
                    {
                        Target = "ObservedSales",
                        ExcludedProducts = dailySales.Select(x => x.ProductId).Distinct().Count() - report.ProductsEvaluated,
                        ExclusionReason = "Incomplete calendar or recorded stockout",
                        AccuracyMeasured = report.ProductsEvaluated > 0,
                        Scope = branchId.HasValue ? "Branch" : "Business",
                        Report = report
                    });
                }
                catch (MerchantBranchScopeException ex)
                {
                    return Results.BadRequest(new { Error = ex.Message });
                }
                catch (MerchantAnalyticsDataException ex)
                {
                    return Results.BadRequest(new { Error = ex.Message });
                }
                catch (ArgumentException ex)
                {
                    return Results.BadRequest(new { Error = ex.Message });
                }
            })
            .RequireAuthorization()
            .RequireRateLimiting("auth")
            .WithName("GetMerchantDemandBacktest")
            .WithTags("Seller AI", "Demand Forecasting");

        return app;
    }
}
