using eMarket.Application.Identity.Addresses.Commands;
using eMarket.Application.Identity.Addresses.Queries;
using eMarket.Application.Identity.Auth.Commands;
using MediatR;

namespace eMarket.Api.Endpoints.Auth;

public static class UserAddressesEndpoints
{
    public static IEndpointRouteBuilder MapUserAddressesEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/users/addresses")
            .WithTags("User Addresses")
            .RequireAuthorization();

        group.MapGet("/", GetAddresses);
        group.MapPost("/", CreateAddress);
        group.MapPut("/{id:guid}", UpdateAddress);
        group.MapDelete("/{id:guid}", DeleteAddress);
        group.MapPut("/{id:guid}/default", SetDefaultAddress);
        return app;
    }

    private static async Task<IResult> GetAddresses(ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetUserAddressesQuery(), cancellationToken);
        return result.IsFailure ? Results.BadRequest(result.Error) : Results.Ok(result.Value);
    }

    private static async Task<IResult> CreateAddress(CreateUserAddressCommand command, ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(command, cancellationToken);
        return result.IsFailure ? Results.BadRequest(result.Error) : Results.Created("/api/users/addresses", null);
    }

    private static async Task<IResult> UpdateAddress(Guid id, UpdateUserAddressCommand command, ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(command with { AddressId = id }, cancellationToken);
        return result.IsFailure ? Results.BadRequest(result.Error) : Results.NoContent();
    }

    private static async Task<IResult> DeleteAddress(Guid id, ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new DeleteUserAddressCommand(id), cancellationToken);
        return result.IsFailure ? Results.BadRequest(result.Error) : Results.NoContent();
    }

    private static async Task<IResult> SetDefaultAddress(Guid id, ISender sender, CancellationToken cancellationToken)
    {
        var result = await sender.Send(new SetDefaultUserAddressCommand(id), cancellationToken);
        return result.IsFailure ? Results.BadRequest(result.Error) : Results.NoContent();
    }
}
