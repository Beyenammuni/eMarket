using eMarket.Api.Common;
using eMarket.Api.Common.Authorization;
using eMarket.Application.Identity.Users.GetUsers;
using eMarket.SharedKernel.Constants;
using eMarket.Application.Identity.Users.Queries.GetUserById;
using eMarket.Application.Identity.Users.SetCustomerIdentityNumber;
using MediatR;

namespace eMarket.Api.Endpoints.Auth;

public static class UserEndpoints
{
    public static IEndpointRouteBuilder MapUserEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app
            .MapGroup("/api/users")
            .WithTags("Users")
            .RequireAuthorization();

        group.MapGet("/", GetUsers)
            .RequireRoles(Roles.Admin, Roles.SuperAdmin);
        group.MapGet("/{userId:guid}", GetUser);

        group.MapPut("/me/identity-number", SetIdentityNumber)
    .RequireAuthorization();
        return app;
    }

    private static async Task<IResult> GetUsers(
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetUsersQuery(),
            cancellationToken);

        return result.IsFailure
            ? ApiResults.Failure(result.Error)
            : Results.Ok(result.Value);
    }
    private static async Task<IResult> SetIdentityNumber(
    SetCustomerIdentityNumberCommand command,
    ISender sender,
    CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            command,
            cancellationToken);

        return result.IsFailure
            ? Results.BadRequest(result.Error)
            : Results.NoContent();
    }
    private static async Task<IResult> GetUser(
        Guid userId,
        ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetUserQuery(userId),
            cancellationToken);

        return result.IsFailure
            ? ApiResults.Failure(result.Error)
            : Results.Ok(result.Value);
    }
}
