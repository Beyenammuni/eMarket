using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Nutrition.Recipes;
using eMarket.SharedKernel.Results;
using MediatR;
namespace eMarket.Application.Nutrition.Recipes.Queries;
public sealed record GetRecipeQuery(Guid RecipeId) : IRequest<Result<Recipe>>;
internal sealed class GetRecipeHandler(ICurrentUser user, IRecipeRepository recipes) : IRequestHandler<GetRecipeQuery, Result<Recipe>>
{
    public async Task<Result<Recipe>> Handle(GetRecipeQuery q, CancellationToken ct)
    {
        if (!user.IsAuthenticated || user.UserId is null) return Result<Recipe>.Failure(new Error("Recipe.User.Required", "Customer authentication is required."));
        var item = await recipes.GetRecipeAsync(q.RecipeId, user.UserId.Value, ct);
        return item is null ? Result<Recipe>.Failure(new Error("Recipe.NotFound", "Recipe not found.")) : Result<Recipe>.Success(item);
    }
}
