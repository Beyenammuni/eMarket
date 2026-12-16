using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Nutrition.Recipes;
using eMarket.SharedKernel.Results;
using FluentValidation;
using MediatR;
namespace eMarket.Application.Nutrition.Recipes.Commands;
public sealed record UpdateRecipeCommand(Guid RecipeId, string Name, int Servings, IReadOnlyList<RecipeIngredientInput> Ingredients) : IRequest<Result<Recipe>>;
public sealed class UpdateRecipeValidator : AbstractValidator<UpdateRecipeCommand>
{
    public UpdateRecipeValidator() { RuleFor(x => x.RecipeId).NotEmpty(); RuleFor(x => x.Name).NotEmpty().MaximumLength(200); RuleFor(x => x.Servings).GreaterThan(0); RuleFor(x => x.Ingredients).Must(x => x is { Count: > 0 and <= 100 }); RuleForEach(x => x.Ingredients).ChildRules(i => { i.RuleFor(x => x.Name).NotEmpty().MaximumLength(200); i.RuleFor(x => x.Quantity).GreaterThan(0); i.RuleFor(x => x.Unit).IsInEnum(); }); }
}
internal sealed class UpdateRecipeHandler(ICurrentUser user, IRecipeRepository recipes, IUnitOfWork uow, RecipeNutritionService nutrition) : IRequestHandler<UpdateRecipeCommand, Result<Recipe>>
{
    public async Task<Result<Recipe>> Handle(UpdateRecipeCommand q, CancellationToken ct)
    {
        if (!user.IsAuthenticated || user.UserId is null) return Result<Recipe>.Failure(new Error("Recipe.User.Required", "Customer authentication is required."));
        var recipe = await recipes.GetRecipeAsync(q.RecipeId, user.UserId.Value, ct);
        if (recipe is null) return Result<Recipe>.Failure(new Error("Recipe.NotFound", "Recipe not found."));
        recipe.UpdateDetails(q.Name, q.Servings); recipe.ClearIngredients();
        foreach (var i in q.Ingredients) recipe.AddIngredient(i.Name, i.Quantity, i.Unit, i.ProductId is null ? null : ProductId.Create(i.ProductId.Value));
        await nutrition.CalculateAsync(recipe, ct); await uow.SaveChangesAsync(ct);
        return Result<Recipe>.Success(recipe);
    }
}
public sealed record DeleteRecipeCommand(Guid RecipeId) : IRequest<Result<bool>>;
internal sealed class DeleteRecipeHandler(ICurrentUser user, IRecipeRepository recipes, IUnitOfWork uow) : IRequestHandler<DeleteRecipeCommand, Result<bool>>
{
    public async Task<Result<bool>> Handle(DeleteRecipeCommand q, CancellationToken ct)
    {
        if (!user.IsAuthenticated || user.UserId is null) return Result<bool>.Failure(new Error("Recipe.User.Required", "Customer authentication is required."));
        var recipe = await recipes.GetRecipeAsync(q.RecipeId, user.UserId.Value, ct);
        if (recipe is null) return Result<bool>.Failure(new Error("Recipe.NotFound", "Recipe not found."));
        recipes.DeleteRecipe(recipe); await uow.SaveChangesAsync(ct); return Result<bool>.Success(true);
    }
}
