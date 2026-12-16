
using eMarket.Application.AI.Shopping.Abstractions;
using Microsoft.AspNetCore.Mvc;

namespace eMarket.Api.Endpoints.Identity;

public static class CustomerShoppingAiEndpoints
{
    public static IEndpointRouteBuilder MapCustomerShoppingAiEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/customer/shopping")
            .WithTags("Customer Shopping AI")
            .RequireAuthorization(policy =>
                policy.RequireAssertion(context =>
                    context.User.IsInRole("Customer") &&
                    !context.User.IsInRole("Seller")));

        group.MapPost("/chat", AskShoppingAssistant)
            .WithName("AskShoppingAssistant");

        return app;
    }

    private static async Task<IResult> AskShoppingAssistant(
        [FromBody] ShoppingChatRequest? request,
        [FromServices] IShoppingAiAssistant assistant,
        CancellationToken cancellationToken)
    {
        if (request is null ||
            string.IsNullOrWhiteSpace(request.Message))
        {
            return Results.BadRequest(new
            {
                message = "Please provide a valid message."
            });
        }

        if (request.Message.Length > 2000)
        {
            return Results.BadRequest(new
            {
                message = "Message cannot exceed 2000 characters."
            });
        }

        var result = await assistant.AskAsync(
            new ShoppingAiAssistantRequest(request.Message.Trim()),
            cancellationToken);

        return Results.Ok(result);
    }

    public sealed record ShoppingChatRequest(string Message);
}
