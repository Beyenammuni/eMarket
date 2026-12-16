using eMarket.Domain.Catalog.Products;
namespace eMarket.Domain.Nutrition.Recipes;
public sealed class RecipeIngredient
{
    private RecipeIngredient() { }
    internal RecipeIngredient(Guid id, Guid recipeId, string name, decimal quantity, MeasurementUnit unit, ProductId? productId) => (Id, RecipeId, Name, Quantity, Unit, ProductId) = (id, recipeId, name, quantity, unit, productId);
    public Guid Id { get; private set; }
    public Guid RecipeId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public decimal Quantity { get; private set; }
    public MeasurementUnit Unit { get; private set; }
    public ProductId? ProductId { get; private set; }
}
