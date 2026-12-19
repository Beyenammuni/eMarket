using eMarket.Api.Common.Authorization;
using eMarket.Application.Businesses.Queries.GetSellerPlanPayments;
using eMarket.Application.Common.Authorization;
using MediatR;

namespace eMarket.Api.Endpoints.Businesses.Queries;

public static class GetSellerPlanPaymentsEndpoint
{
    public static IEndpointRouteBuilder MapGetSellerPlanPaymentsEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/api/businesses/{businessId:guid}/seller-plan-payments",
                async (
                    Guid businessId,
                    ISender sender,
                    CancellationToken cancellationToken) =>
                {
                    var result = await sender.Send(
                        new GetSellerPlanPaymentsQuery(businessId),
                        cancellationToken);

                    return Results.Ok(result);
                })
            .RequireBusinessPermission(Permissions.Business.View)
            .WithName("GetSellerPlanPayments")
            .WithTags("Seller Plans");

        return app;
    }
}
