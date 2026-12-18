using eMarket.Api.Common;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Reports.Queries.GetPlatformRevenueSummary;
using eMarket.SharedKernel.Constants;
using MediatR;

namespace eMarket.Api.Endpoints.Admin;

public static class PlatformRevenueEndpoints
{
    public static IEndpointRouteBuilder MapPlatformRevenueEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/revenue/summary", async (
            DateTime fromUtc,
            DateTime toUtc,
            ICurrentUser currentUser,
            ISender sender,
            CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return ApiResults.Unauthorized();

            if (!currentUser.IsInRole(Roles.Admin) &&
                !currentUser.IsInRole(Roles.SuperAdmin))
                return ApiResults.Forbidden();

            var result = await sender.Send(
                new GetPlatformRevenueSummaryQuery(fromUtc, toUtc), ct);

            return result.IsFailure
                ? ApiResults.Failure(result.Error)
                : Results.Ok(result.Value);
        })
        .RequireAuthorization()
        .WithName("GetPlatformRevenueSummary")
        .WithTags("Admin Revenue");

        return app;
    }
}
