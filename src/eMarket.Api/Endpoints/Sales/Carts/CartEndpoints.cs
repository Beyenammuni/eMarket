using eMarket.Api.Common;
using eMarket.Api.Common.Authorization;
using eMarket.Application.Common.Authorization;
using eMarket.Application.Sales.Carts.Commands.AddToCart;
using eMarket.Application.Sales.Carts.Commands.ClearCart;
using eMarket.Application.Sales.Carts.Commands.RemoveFromCart;
using eMarket.Application.Sales.Carts.Commands.UpdateCartItem;
using eMarket.Application.Sales.Carts.Queries.GetCart;
using eMarket.Application.Nutrition.Basket.Queries.GetSmartBasket;
using eMarket.SharedKernel.Constants;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace eMarket.Api.Endpoints.Sales.Carts;

public static class CartEndpoints
{
    public static IEndpointRouteBuilder MapCartEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/cart")
            .WithTags("Cart");
        
        group.MapGet(
            "/",
            GetCart)
            .RequireRoles(Roles.Customer);

        group.MapGet("/nutrition", GetSmartBasket)
            .RequireRoles(Roles.Customer);

        group.MapPost(
            "/items",
            AddToCart)
            .RequireRoles(Roles.Customer);

        group.MapDelete(
            "/items/{productId:guid}",
            RemoveFromCart)
            .RequireRoles(Roles.Customer);

        group.MapDelete(
            "/",
            ClearCart)
            .RequireRoles(Roles.Customer);

        group.MapPut(
           "/items/{productId:guid}",
           UpdateCartItem)
           .RequireRoles(eMarket.SharedKernel.Constants.Roles.Customer);
        return app;
    }

    private static async Task<IResult> GetCart(
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetCartQuery(),
            cancellationToken);

        if (result.IsFailure)
        {
            return ApiResults.Failure(result.Error);
        }

        return Results.Ok(result.Value);
    }

    private static async Task<IResult> GetSmartBasket(
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(new GetSmartBasketQuery(), cancellationToken);
        return result.IsFailure ? ApiResults.Failure(result.Error) : Results.Ok(result.Value);
    }

    private static async Task<IResult> AddToCart(
        [FromBody] AddToCartCommand command,
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            command,
            cancellationToken);

        if (result.IsFailure)
        {
            return ApiResults.Failure(result.Error);
        }

        return Results.NoContent();
    }

    private static async Task<IResult> RemoveFromCart(
     Guid productId,
     [FromQuery] Guid? variantId,
     [FromServices] ISender sender,
     CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RemoveFromCartCommand(productId, variantId),
            cancellationToken);

        if (result.IsFailure)
        {
            return ApiResults.Failure(result.Error);
        }

        return Results.NoContent();
    }
    private static async Task<IResult> ClearCart(
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new ClearCartCommand(),
            cancellationToken);

        if (result.IsFailure)
        {
            return ApiResults.Failure(result.Error);
        }

        return Results.NoContent();
    }
    private static async Task<IResult> UpdateCartItem(
        Guid productId,
        [FromBody] UpdateCartItemRequest request,
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var command = new UpdateCartItemCommand(
    productId,
    request.Quantity,
    request.VariantId);

        var result = await sender.Send(
            command,
            cancellationToken);

        if (result.IsFailure)
        {
            return ApiResults.Failure(result.Error);
        }

        return Results.NoContent();
    }
}
