using eMarket.Domain.Nutrition.Recipes;
namespace eMarket.Application.Common.IRepositories;
public interface IRecipeRepository
{
    Task<Recipe?> GetRecipeAsync(Guid recipeId, Guid ownerUserId, CancellationToken ct);
    Task AddRecipeAsync(Recipe recipe, CancellationToken ct);
    void DeleteRecipe(Recipe recipe);
    Task<WeeklyMealPlan?> GetPlanAsync(Guid planId, Guid ownerUserId, CancellationToken ct);
    Task AddPlanAsync(WeeklyMealPlan plan, CancellationToken ct);
}
