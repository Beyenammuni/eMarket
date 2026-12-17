using eMarket.Api.Common;
using eMarket.Application.AI.Nutrition.Abstractions;
using eMarket.Application.Catalog.Nutrition.Queries.AnalyzeProductNutrition;
using eMarket.Application.Identity.Health.Commands.GrantConsent;
using eMarket.Application.Identity.Health.Commands.ManageAllergies;
using eMarket.Application.Identity.Health.Commands.ManageDietaryPreferences;
using eMarket.Application.Identity.Health.Commands.ManageNutritionGoals;
using eMarket.Application.Identity.Health.Commands.RevokeConsent;
using eMarket.Application.Identity.Health.Queries.GetCustomerHealthProfile;
using eMarket.Application.Identity.Health.Queries.GetNutritionRecommendations;
using eMarket.Application.Nutrition.Queries.SearchNutritionProducts;
using eMarket.Application.Nutrition.Services;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Common;
using eMarket.Domain.Identity.Health;
using MediatR;
using Microsoft.AspNetCore.Mvc;

namespace eMarket.Api.Endpoints.Identity;
public static class CustomerHealthProfileEndpoints
{
    public static IEndpointRouteBuilder MapCustomerHealthProfileEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/customer/health-profile")
            .WithTags("Customer Health Profile")
            .RequireAuthorization(policy =>
    policy.RequireAssertion(context =>
        context.User.IsInRole("Customer") &&
        !context.User.IsInRole("Seller")));

        var nutritionGroup = app.MapGroup("/api/customer/nutrition")
    .WithTags("Customer Nutrition")
    .RequireAuthorization(policy =>
        policy.RequireAssertion(context =>
            context.User.IsInRole("Customer") &&
            !context.User.IsInRole("Seller")));

        nutritionGroup.MapPost("/chat", AskNutritionAssistant);

        nutritionGroup.MapGet("/recommendations", GetRecommendations)
            .WithName("GetNutritionRecommendations");

        nutritionGroup.MapGet(
    "/products/{productId:guid}/analysis",
    AnalyzeProduct);

        nutritionGroup.MapPost(
    "/products/search",
    SearchNutritionProducts);

        group.MapGet("/", GetProfile);

        group.MapPost("/consent", GrantConsent);

        group.MapDelete("/consent", RevokeConsent);

        group.MapPost("/allergies", AddAllergy);

        group.MapDelete("/allergies/{allergen:int}", RemoveAllergy);

        group.MapPut("/dietary-preferences", SetDietaryPreferences);

        group.MapPut("/nutrition-goals", SetNutritionGoals);


        return app;
    }

    private static async Task<IResult> GetProfile(
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetCustomerHealthProfileQuery(),
            cancellationToken);

        if (result.IsFailure)
            return ApiResults.Failure(result.Error);

        return Results.Ok(result.Value);
    }
    private static async Task<IResult> AskNutritionAssistant(
    [FromBody] NutritionChatRequest? request,
    [FromServices] INutritionAiAssistant assistant,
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
            new NutritionAiAssistantRequest(request.Message.Trim()),
            cancellationToken);

        return Results.Ok(result);
    }

    private static async Task<IResult> GetRecommendations(
        int? take,
        decimal? maxBudget,
        Currency? currency,
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GetNutritionRecommendationsQuery(take ?? 20, maxBudget, currency),
            cancellationToken);

        if (result.IsFailure)
            return ApiResults.Failure(result.Error);

        return Results.Ok(result.Value);
    }
    private static async Task<IResult> GrantConsent(
        [FromBody] GrantConsentRequest request,
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new GrantHealthProfileConsentCommand(request.ConsentVersion),
            cancellationToken);

        if (result.IsFailure)
            return ApiResults.Failure(result.Error);

        return Results.Ok(result.Value);
    }
    private static async Task<IResult> AnalyzeProduct(
    Guid productId,
    [FromServices] ISender sender,
    CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new AnalyzeProductNutritionQuery(productId),
            cancellationToken);

        if (result.IsFailure)
            return ApiResults.Failure(result.Error);

        return Results.Ok(result.Value);
    }
    private static async Task<IResult> SearchNutritionProducts(
    [FromBody] NutritionProductSearchCriteria criteria,
    [FromServices] ISender sender,
    CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new SearchNutritionProductsQuery(criteria),
            cancellationToken);

        if (result.IsFailure)
            return ApiResults.Failure(result.Error);

        return Results.Ok(result.Value);
    }
    private static async Task<IResult> RevokeConsent(
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RevokeHealthProfileConsentCommand(),
            cancellationToken);

        if (result.IsFailure)
            return ApiResults.Failure(result.Error);

        return Results.NoContent();
    }

    private static async Task<IResult> AddAllergy(
        [FromBody] AddAllergyRequest request,
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new AddCustomerAllergyCommand(request.Allergen),
            cancellationToken);

        if (result.IsFailure)
            return ApiResults.Failure(result.Error);

        return Results.NoContent();
    }

    private static async Task<IResult> RemoveAllergy(
        int allergen,
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new RemoveCustomerAllergyCommand((AllergenType)allergen),
            cancellationToken);

        if (result.IsFailure)
            return ApiResults.Failure(result.Error);

        return Results.NoContent();
    }

    private static async Task<IResult> SetDietaryPreferences(
        [FromBody] SetDietaryPreferencesRequest request,
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new SetCustomerDietaryPreferencesCommand(request.Preferences),
            cancellationToken);

        if (result.IsFailure)
            return ApiResults.Failure(result.Error);

        return Results.NoContent();
    }

    private static async Task<IResult> SetNutritionGoals(
        [FromBody] SetNutritionGoalsRequest request,
        [FromServices] ISender sender,
        CancellationToken cancellationToken)
    {
        var result = await sender.Send(
            new SetCustomerNutritionGoalsCommand(request.Goals),
            cancellationToken);

        if (result.IsFailure)
            return ApiResults.Failure(result.Error);

        return Results.NoContent();
    }

    public sealed record GrantConsentRequest(string ConsentVersion);
    public sealed record NutritionChatRequest(string Message);
    public sealed record AddAllergyRequest(AllergenType Allergen);

    public sealed record SetDietaryPreferencesRequest(
        IReadOnlyCollection<DietaryPreference> Preferences);

    public sealed record SetNutritionGoalsRequest(
        IReadOnlyCollection<NutritionGoal> Goals);
}
