using eMarket.Api.Common;
using eMarket.Api.Common.Authorization;
using eMarket.Application.Common.Constants;
using eMarket.Application.Reports.Queries.GetMerchantAiInsights;
using MediatR;

namespace eMarket.Api.Endpoints.Reports;

public static class GetMerchantAiInsightsEndpoint
{
    public static IEndpointRouteBuilder MapGetMerchantAiInsightsEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/api/seller/ai/insights",
                async (
                    Guid? branchId,
                    Guid? businessId,
                    DateTime? fromUtc,
                    DateTime? toUtc,
                    ISender sender,
                    CancellationToken cancellationToken) =>
                {
                    var result = await sender.Send(
                        new GetMerchantAiInsightsQuery(branchId, fromUtc, toUtc, businessId),
                        cancellationToken);

                    return result.IsFailure
                        ? ApiResults.Failure(result.Error)
                        : Results.Ok(result.Value);
                })
            .RequireAuthorization()
            .RequireSellerPlanFeature(SellerPlanFeatureCodes.AI.DemandForecasting)
            .WithName("GetMerchantAiInsights")
            .WithTags("Seller AI");

        return app;
    }
}
