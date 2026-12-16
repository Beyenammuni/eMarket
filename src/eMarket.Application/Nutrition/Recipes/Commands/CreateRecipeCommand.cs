using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Nutrition.Recipes;
using eMarket.SharedKernel.Results;
using FluentValidation;
using MediatR;
namespace eMarket.Application.Nutrition.Recipes.Commands;
public sealed record RecipeIngredientInput(string Name, decimal Quantity, MeasurementUnit Unit, Guid? ProductId);
public sealed record CreateRecipeCommand(string Name, int Servings, IReadOnlyList<RecipeIngredientInput> Ingredients) : IRequest<Result<Recipe>>;
public sealed class CreateRecipeValidator : AbstractValidator<CreateRecipeCommand>
{
    public CreateRecipeValidator() { RuleFor(x => x.Name).NotEmpty().MaximumLength(200); RuleFor(x => x.Servings).GreaterThan(0); RuleFor(x => x.Ingredients).Must(x => x is { Count: > 0 and <= 100 }); RuleForEach(x => x.Ingredients).ChildRules(i => { i.RuleFor(x => x.Name).NotEmpty().MaximumLength(200); i.RuleFor(x => x.Quantity).GreaterThan(0); i.RuleFor(x => x.Unit).IsInEnum(); }); }
}
internal sealed class CreateRecipeHandler(ICurrentUser current, IRecipeRepository recipes, IUnitOfWork uow, RecipeNutritionService nutrition) : IRequestHandler<CreateRecipeCommand, Result<Recipe>>
{
    public async Task<Result<Recipe>> Handle(CreateRecipeCommand request, CancellationToken ct)
    {
        if (!current.IsAuthenticated || current.UserId is null) return Result<Recipe>.Failure(new Error("Recipe.User.Required", "Customer authentication is required."));
        var recipe = Recipe.Create(current.UserId.Value, request.Name, request.Servings);
        foreach (var ingredient in request.Ingredients) recipe.AddIngredient(ingredient.Name, ingredient.Quantity, ingredient.Unit, ingredient.ProductId is null ? null : ProductId.Create(ingredient.ProductId.Value));
        await nutrition.CalculateAsync(recipe, ct);
        await recipes.AddRecipeAsync(recipe, ct); await uow.SaveChangesAsync(ct);
        return Result<Recipe>.Success(recipe);
    }
}
