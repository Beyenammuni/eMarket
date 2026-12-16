namespace eMarket.Domain.Nutrition.Recipes;
public sealed class MealPlanEntry
{
    private MealPlanEntry() { }
    internal MealPlanEntry(Guid id, Guid weeklyMealPlanId, Guid recipeId, DateOnly date, string mealType, int servings) => (Id, WeeklyMealPlanId, RecipeId, Date, MealType, Servings) = (id, weeklyMealPlanId, recipeId, date, mealType, servings);
    public Guid Id { get; private set; }
    public Guid WeeklyMealPlanId { get; private set; }
    public Guid RecipeId { get; private set; }
    public DateOnly Date { get; private set; }
    public string MealType { get; private set; } = string.Empty;
    public int Servings { get; private set; }
}
