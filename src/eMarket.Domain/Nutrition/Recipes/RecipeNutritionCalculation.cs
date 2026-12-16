namespace eMarket.Domain.Nutrition.Recipes;
public sealed class RecipeNutritionCalculation
{
    private RecipeNutritionCalculation() { }
    public Guid Id { get; private set; }
    public Guid RecipeId { get; private set; }
    public DateTime CalculatedAtUtc { get; private set; }
    public bool IsComplete { get; private set; }
    public string MethodVersion { get; private set; } = string.Empty;
    public decimal? EnergyKcalPerServing { get; private set; }
    public decimal? ProteinGramsPerServing { get; private set; }
    public decimal? CarbohydratesGramsPerServing { get; private set; }
    public decimal? FatGramsPerServing { get; private set; }
    public string? MissingIngredientIds { get; private set; }
    public static RecipeNutritionCalculation Create(Guid recipeId, int servings, bool complete, string methodVersion, decimal? energyKcal, decimal? proteinGrams, decimal? carbohydratesGrams, decimal? fatGrams, IEnumerable<Guid> missingIngredientIds)
    {
        if (recipeId == Guid.Empty || servings <= 0) throw new ArgumentException("Recipe and servings are required.");
        if (string.IsNullOrWhiteSpace(methodVersion)) throw new ArgumentException("Method version is required.", nameof(methodVersion));
        var missing = string.Join(',', missingIngredientIds);
        if (complete && (missing.Length != 0 || energyKcal is null || proteinGrams is null || carbohydratesGrams is null || fatGrams is null)) throw new ArgumentException("Complete calculation requires all totals and no missing ingredients.");
        if (!complete && (energyKcal.HasValue || proteinGrams.HasValue || carbohydratesGrams.HasValue || fatGrams.HasValue)) throw new ArgumentException("Incomplete calculation cannot carry precise totals.");
        if (new[] { energyKcal, proteinGrams, carbohydratesGrams, fatGrams }.Any(x => x < 0)) throw new ArgumentOutOfRangeException(nameof(energyKcal));
        return new() { Id = Guid.NewGuid(), RecipeId = recipeId, CalculatedAtUtc = DateTime.UtcNow, IsComplete = complete, MethodVersion = methodVersion, EnergyKcalPerServing = energyKcal / servings, ProteinGramsPerServing = proteinGrams / servings, CarbohydratesGramsPerServing = carbohydratesGrams / servings, FatGramsPerServing = fatGrams / servings, MissingIngredientIds = missing.Length == 0 ? null : missing };
    }
}
