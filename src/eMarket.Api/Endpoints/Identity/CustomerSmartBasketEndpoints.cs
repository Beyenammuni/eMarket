using eMarket.Api.Common;
using eMarket.Application.Identity.Health.Queries.AnalyzeSmartBasket;
using MediatR;

namespace eMarket.Api.Endpoints.Identity;

public static class CustomerSmartBasketEndpoints
{
    public static IEndpointRouteBuilder MapCustomerSmartBasketEndpoints(
        this IEndpointRouteBuilder app)
    {
        app.MapGet(
                "/api/customer/nutrition/smart-basket",
                async (ISender sender, CancellationToken cancellationToken) =>
                {
                    var result = await sender.Send(
                        new AnalyzeSmartBasketQuery(),
                        cancellationToken);

                    return result.IsFailure
                        ? ApiResults.Failure(result.Error)
                        : Results.Ok(result.Value);
                })
            .RequireAuthorization(policy =>
                policy.RequireAssertion(context =>
                    context.User.IsInRole("Customer") &&
                    !context.User.IsInRole("Seller")))
            .WithName("AnalyzeCustomerSmartBasket")
            .WithTags("Customer Nutrition");

        return app;
    }
}
