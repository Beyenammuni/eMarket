namespace eMarket.Domain.Nutrition.Recipes;
public sealed class WeeklyMealPlan
{
    private WeeklyMealPlan() { }
    private readonly List<MealPlanEntry> _entries = [];
    public Guid Id { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public DateOnly WeekStart { get; private set; }
    public IReadOnlyCollection<MealPlanEntry> Entries => _entries.AsReadOnly();
    public bool RemoveEntry(Guid entryId) { var item = _entries.FirstOrDefault(x => x.Id == entryId); return item is not null && _entries.Remove(item); }
    public void ClearEntries() => _entries.Clear();
    public static WeeklyMealPlan Create(Guid ownerUserId, DateOnly weekStart)
    {
        if (ownerUserId == Guid.Empty) throw new ArgumentException("Owner is required.", nameof(ownerUserId));
        if (weekStart.DayOfWeek != DayOfWeek.Monday) throw new ArgumentException("Week must start Monday.", nameof(weekStart));
        return new() { Id = Guid.NewGuid(), OwnerUserId = ownerUserId, WeekStart = weekStart };
    }
    public void AddEntry(Guid recipeId, DateOnly date, string mealType, int servings)
    {
        if (recipeId == Guid.Empty || date < WeekStart || date >= WeekStart.AddDays(7)) throw new ArgumentException("Entry must fall within this plan week.");
        if (string.IsNullOrWhiteSpace(mealType) || mealType.Length > 40) throw new ArgumentException("Meal type is required.", nameof(mealType));
        if (servings <= 0) throw new ArgumentOutOfRangeException(nameof(servings));
        _entries.Add(new(Guid.NewGuid(), Id, recipeId, date, mealType.Trim(), servings));
    }
}
