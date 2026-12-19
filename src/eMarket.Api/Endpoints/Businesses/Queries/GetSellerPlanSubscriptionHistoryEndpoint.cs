using eMarket.Api.Common.Authorization;
using eMarket.Application.Businesses.Queries.GetSellerPlanSubscriptionHistory;
using eMarket.Application.Common.Authorization;
using MediatR;

namespace eMarket.Api.Endpoints.Businesses.Queries;

public static class GetSellerPlanSubscriptionHistoryEndpoint
{
    public static IEndpointRouteBuilder MapGetSellerPlanSubscriptionHistoryEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapGet(
            "/api/businesses/{businessId:guid}/seller-plan-subscriptions",
            async (
                Guid businessId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetSellerPlanSubscriptionHistoryQuery(businessId),
                    cancellationToken);

                return Results.Ok(result);
            })
            .RequireBusinessPermission(Permissions.Business.View)
            .WithName("GetSellerPlanSubscriptionHistory")
            .WithTags("Seller Plans");

        return app;
    }
}
