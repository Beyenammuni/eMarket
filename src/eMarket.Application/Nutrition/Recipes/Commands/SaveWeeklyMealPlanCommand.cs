using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.IRepositories;
using eMarket.Application.Nutrition.Allergens;
using eMarket.Application.Nutrition.DietaryCompatibility;
using eMarket.Domain.Identity.Health;
using eMarket.Domain.Nutrition.Recipes;
using eMarket.SharedKernel.Results;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
namespace eMarket.Application.Nutrition.Recipes.Commands;
public sealed record MealPlanInput(Guid RecipeId, DateOnly Date, string MealType, int Servings);
public sealed record SaveWeeklyMealPlanCommand(Guid? PlanId, DateOnly WeekStart, IReadOnlyList<MealPlanInput> Entries) : IRequest<Result<WeeklyMealPlan>>;
public sealed class SaveWeeklyMealPlanValidator : AbstractValidator<SaveWeeklyMealPlanCommand>
{
    public SaveWeeklyMealPlanValidator() { RuleFor(x => x.WeekStart).Must(x => x.DayOfWeek == DayOfWeek.Monday); RuleFor(x => x.Entries).Must(x => x is { Count: > 0 and <= 42 }).Must((command, entries) => entries is not null && entries.All(e => e.Date >= command.WeekStart && e.Date < command.WeekStart.AddDays(7))); RuleForEach(x => x.Entries).ChildRules(e => { e.RuleFor(x => x.RecipeId).NotEmpty(); e.RuleFor(x => x.MealType).NotEmpty().MaximumLength(40); e.RuleFor(x => x.Servings).GreaterThan(0); }); }
}
internal sealed class SaveWeeklyMealPlanHandler(ICurrentUser user, IRecipeRepository recipes, IProductRepository products, IIdentityDbContext health, IUnitOfWork uow, AllergenSafetyEvaluator allergens, DietaryCompatibilityEvaluator dietary) : IRequestHandler<SaveWeeklyMealPlanCommand, Result<WeeklyMealPlan>>
{
    public async Task<Result<WeeklyMealPlan>> Handle(SaveWeeklyMealPlanCommand q, CancellationToken ct)
    {
        if (!user.IsAuthenticated || user.UserId is null) return Result<WeeklyMealPlan>.Failure(new Error("MealPlan.User.Required", "Customer authentication is required."));
        var profile = await health.CustomerHealthProfiles.AsNoTracking().Include(x => x.Allergies).Include(x => x.DietaryPreferences).FirstOrDefaultAsync(x => x.Id == user.UserId, ct);
        if (profile is null || !profile.HasActiveConsent)
            return Result<WeeklyMealPlan>.Failure(new Error("MealPlan.Consent.Required", "An active health profile consent is required to apply allergy and dietary restrictions."));
        foreach (var id in q.Entries.Select(x => x.RecipeId).Distinct())
            {
                var recipe = await recipes.GetRecipeAsync(id, user.UserId.Value, ct);
                if (recipe is null) return Result<WeeklyMealPlan>.Failure(new Error("MealPlan.Recipe.ForbiddenOrMissing", "A plan entry references a recipe that is unavailable to this customer."));
                foreach (var ingredient in recipe.Ingredients)
                {
                    if (ingredient.ProductId is null) return Result<WeeklyMealPlan>.Failure(new Error("MealPlan.Ingredient.Unverified", "Meal plan safety cannot be checked for an ingredient without a linked catalog product."));
                    var product = await products.GetByIdAsync(ingredient.ProductId, ct);
                    if (product is null) return Result<WeeklyMealPlan>.Failure(new Error("MealPlan.Product.Missing", "A linked ingredient product is unavailable."));
                    var allergy = allergens.Evaluate(product, profile);
                    if (allergy.Status != AllergenSafetyStatus.NoKnownConflict) return Result<WeeklyMealPlan>.Failure(new Error("MealPlan.Allergen.NotCleared", $"Ingredient '{ingredient.Name}' has allergy status {allergy.Status}."));
                    var dietaryStatus = dietary.Evaluate(product, profile).Preferences;
                    if (dietaryStatus.Any(x => x.Status != DietaryCompatibilityStatus.Compatible)) return Result<WeeklyMealPlan>.Failure(new Error("MealPlan.Dietary.NotCleared", $"Ingredient '{ingredient.Name}' does not have verified compatibility with every saved dietary preference."));
                }
            }

        WeeklyMealPlan plan;
        if (q.PlanId is null) { plan = WeeklyMealPlan.Create(user.UserId.Value, q.WeekStart); await recipes.AddPlanAsync(plan, ct); }
        else { var existing = await recipes.GetPlanAsync(q.PlanId.Value, user.UserId.Value, ct); if (existing is null) return Result<WeeklyMealPlan>.Failure(new Error("MealPlan.NotFound", "Meal plan not found.")); plan = existing; if (plan.WeekStart != q.WeekStart) return Result<WeeklyMealPlan>.Failure(new Error("MealPlan.Week.Immutable", "Meal plan week cannot be changed.")); plan.ClearEntries(); }
        foreach (var entry in q.Entries) plan.AddEntry(entry.RecipeId, entry.Date, entry.MealType, entry.Servings);
        await uow.SaveChangesAsync(ct); return Result<WeeklyMealPlan>.Success(plan);
    }
}
