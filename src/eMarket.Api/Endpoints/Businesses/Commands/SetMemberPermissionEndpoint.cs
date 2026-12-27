
using eMarket.Api.Common;
using eMarket.Api.Common.Authorization;
using eMarket.Application.Businesses.Commands.SetMemberPermission;
using eMarket.Application.Businesses.Queries.GetMemberPermissions;
using eMarket.Application.Common.Authorization;
using MediatR;

namespace eMarket.Api.Endpoints.Businesses;

public static class SetMemberPermissionEndpoint
{
    public static IEndpointRouteBuilder MapSetMemberPermissionEndpoint(
        this IEndpointRouteBuilder app)
    {
        app.MapGet(
            "/api/businesses/{businessId:guid}/members/{userId:guid}/permissions",
            async (
                Guid businessId,
                Guid userId,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var result = await sender.Send(
                    new GetMemberPermissionsQuery(businessId, userId),
                    cancellationToken);

                if (result.IsFailure)
                    return ApiResults.Failure(result.Error);

                return Results.Ok(result.Value);
            })
            .WithName("GetMemberPermissions")
            .WithTags("Businesses")
            .RequireAuthorization();

        app.MapPut(
            "/api/businesses/{businessId:guid}/members/{userId:guid}/permissions",
            async (
                Guid businessId,
                Guid userId,
                SetMemberPermissionRequest request,
                ISender sender,
                CancellationToken cancellationToken) =>
            {
                var command = new SetMemberPermissionCommand(
                    businessId,
                    userId,
                    request.Permission,
                    request.IsGranted);

                var result = await sender.Send(
                    command,
                    cancellationToken);

                if (result.IsFailure)
                    return ApiResults.Failure(result.Error);

                return Results.NoContent();
            })
            .WithName("SetMemberPermission")
            .WithTags("Businesses")
           .RequireAuthorization();

        return app;
    }
}

public sealed record SetMemberPermissionRequest(
    string Permission,
    bool? IsGranted);
