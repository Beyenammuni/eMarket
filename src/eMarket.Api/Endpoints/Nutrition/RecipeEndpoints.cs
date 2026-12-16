using eMarket.Api.Common;
using eMarket.Api.Common.Authorization;
using eMarket.Application.Nutrition.Recipes.Commands;
using eMarket.Application.Nutrition.Recipes.Queries;
using eMarket.Application.Nutrition.Recipes;
using eMarket.SharedKernel.Constants;
using MediatR;
using Microsoft.AspNetCore.Mvc;
namespace eMarket.Api.Endpoints.Nutrition;
public static class RecipeEndpoints
{
    public static IEndpointRouteBuilder MapRecipeEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/nutrition/recipes").RequireRoles(Roles.Customer).WithTags("Nutrition Recipes");
        group.MapPost("/", async ([FromBody] CreateRecipeCommand? q, ISender sender, CancellationToken ct) =>
        { if (q is null) return Results.BadRequest(); var r = await sender.Send(q, ct); return r.IsFailure ? ApiResults.Failure(r.Error) : Results.Created($"/api/nutrition/recipes/{r.Value!.Id}", r.Value); });
        group.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
        { var r = await sender.Send(new GetRecipeQuery(id), ct); return r.IsFailure ? ApiResults.Failure(r.Error) : Results.Ok(r.Value); });
        group.MapPut("/{id:guid}", async (Guid id, [FromBody] UpdateRecipeBody body, ISender sender, CancellationToken ct) =>
        { var r = await sender.Send(new UpdateRecipeCommand(id, body.Name, body.Servings, body.Ingredients), ct); return r.IsFailure ? ApiResults.Failure(r.Error) : Results.Ok(r.Value); });
        group.MapDelete("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
        { var r = await sender.Send(new DeleteRecipeCommand(id), ct); return r.IsFailure ? ApiResults.Failure(r.Error) : Results.NoContent(); });
        group.MapPost("/plans", async ([FromBody] SaveWeeklyMealPlanCommand? q, ISender sender, CancellationToken ct) =>
        { if (q is null) return Results.BadRequest(); var r = await sender.Send(q, ct); return r.IsFailure ? ApiResults.Failure(r.Error) : Results.Created($"/api/nutrition/recipes/plans/{r.Value!.Id}", r.Value); });
        group.MapPut("/plans/{id:guid}", async (Guid id, [FromBody] WeeklyMealPlanBody body, ISender sender, CancellationToken ct) =>
        { var r = await sender.Send(new SaveWeeklyMealPlanCommand(id, body.WeekStart, body.Entries), ct); return r.IsFailure ? ApiResults.Failure(r.Error) : Results.Ok(r.Value); });
        group.MapGet("/plans/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
        { var r = await sender.Send(new GetWeeklyMealPlanQuery(id), ct); return r.IsFailure ? ApiResults.Failure(r.Error) : Results.Ok(r.Value); });
        group.MapGet("/plans/{id:guid}/shopping-list", async (Guid id, Guid? businessId, Guid? branchId, ISender sender, CancellationToken ct) =>
        { var r = await sender.Send(new GetSmartShoppingListQuery(id, businessId, branchId), ct); return r.IsFailure ? ApiResults.Failure(r.Error) : Results.Ok(r.Value); });
        return app;
    }
    public sealed record UpdateRecipeBody(string Name, int Servings, IReadOnlyList<RecipeIngredientInput> Ingredients);
    public sealed record WeeklyMealPlanBody(DateOnly WeekStart, IReadOnlyList<MealPlanInput> Entries);
}
