using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Nutrition.Recipes;
using Microsoft.EntityFrameworkCore;
namespace eMarket.Infrastructure.Persistence.Repositories;
public sealed class RecipeRepository(AppDbContext db) : IRecipeRepository
{
    public Task<Recipe?> GetRecipeAsync(Guid id, Guid owner, CancellationToken ct) => db.Recipes.Include(x => x.Ingredients).Include(x => x.NutritionCalculation).FirstOrDefaultAsync(x => x.Id == id && x.OwnerUserId == owner, ct);
    public async Task AddRecipeAsync(Recipe recipe, CancellationToken ct) { await db.Recipes.AddAsync(recipe, ct); }
    public void DeleteRecipe(Recipe recipe) => db.Recipes.Remove(recipe);
    public Task<WeeklyMealPlan?> GetPlanAsync(Guid id, Guid owner, CancellationToken ct) => db.WeeklyMealPlans.Include(x => x.Entries).FirstOrDefaultAsync(x => x.Id == id && x.OwnerUserId == owner, ct);
    public async Task AddPlanAsync(WeeklyMealPlan plan, CancellationToken ct) { await db.WeeklyMealPlans.AddAsync(plan, ct); }
}
