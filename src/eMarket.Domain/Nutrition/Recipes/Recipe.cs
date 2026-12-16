using eMarket.Domain.Catalog.Products;
namespace eMarket.Domain.Nutrition.Recipes;
public sealed class Recipe
{
    private Recipe() { }
    private readonly List<RecipeIngredient> _ingredients = [];
    public Guid Id { get; private set; }
    public Guid OwnerUserId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public int Servings { get; private set; }
    public IReadOnlyCollection<RecipeIngredient> Ingredients => _ingredients.AsReadOnly();
    public RecipeNutritionCalculation? NutritionCalculation { get; private set; }
    public void UpdateDetails(string name, int servings)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200) throw new ArgumentException("Recipe name is required (max 200 characters).", nameof(name));
        if (servings <= 0) throw new ArgumentOutOfRangeException(nameof(servings));
        Name = name.Trim(); Servings = servings; NutritionCalculation = null;
    }
    public bool RemoveIngredient(Guid ingredientId)
    {
        var ingredient = _ingredients.FirstOrDefault(x => x.Id == ingredientId);
        if (ingredient is null) return false;
        _ingredients.Remove(ingredient); NutritionCalculation = null; return true;
    }
    public void ClearIngredients() { _ingredients.Clear(); NutritionCalculation = null; }
    public static Recipe Create(Guid ownerUserId, string name, int servings)
    {
        if (ownerUserId == Guid.Empty) throw new ArgumentException("Owner is required.", nameof(ownerUserId));
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200) throw new ArgumentException("Recipe name is required (max 200 characters).", nameof(name));
        if (servings <= 0) throw new ArgumentOutOfRangeException(nameof(servings));
        return new Recipe { Id = Guid.NewGuid(), OwnerUserId = ownerUserId, Name = name.Trim(), Servings = servings };
    }
    public void AddIngredient(string name, decimal quantity, MeasurementUnit unit, ProductId? productId = null)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 200) throw new ArgumentException("Ingredient name is required.", nameof(name));
        if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity));
        if (!Enum.IsDefined(unit)) throw new ArgumentOutOfRangeException(nameof(unit));
        _ingredients.Add(new(Guid.NewGuid(), Id, name.Trim(), quantity, unit, productId));
        NutritionCalculation = null;
    }
    public void SetNutritionCalculation(RecipeNutritionCalculation calculation)
    {
        ArgumentNullException.ThrowIfNull(calculation);
        if (calculation.RecipeId != Id) throw new ArgumentException("Calculation belongs to another recipe.", nameof(calculation));
        NutritionCalculation = calculation;
    }
}
