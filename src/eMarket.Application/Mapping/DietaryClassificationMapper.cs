using eMarket.Application.Nutrition.Services;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Nutrition;

namespace eMarket.Application.Mapping;

public static class DietaryClassificationMapper
{
    public static IReadOnlyCollection<ProductDietaryClassification> Map(
        ProductId productId,
        NutritionDataResult data)
    {
        ArgumentNullException.ThrowIfNull(productId);
        ArgumentNullException.ThrowIfNull(data);

        var classifications =
            new Dictionary<DietaryClassificationType, ProductDietaryClassification>();

        foreach (var tag in data.IngredientAnalysisTags)
        {
            var normalizedTag = tag.Trim().ToLowerInvariant();

            if (normalizedTag.EndsWith(":non-vegan", StringComparison.Ordinal))
            {
                Add(
                    DietaryClassificationType.Vegan,
                    DietaryCompatibilityStatus.NotCompatible,
                    tag);
            }
            else if (normalizedTag.EndsWith(":vegan", StringComparison.Ordinal))
            {
                Add(
                    DietaryClassificationType.Vegan,
                    DietaryCompatibilityStatus.Compatible,
                    tag);
            }
            else if (normalizedTag.EndsWith(":non-vegetarian", StringComparison.Ordinal))
            {
                Add(
                    DietaryClassificationType.Vegetarian,
                    DietaryCompatibilityStatus.NotCompatible,
                    tag);
            }
            else if (normalizedTag.EndsWith(":vegetarian", StringComparison.Ordinal))
            {
                Add(
                    DietaryClassificationType.Vegetarian,
                    DietaryCompatibilityStatus.Compatible,
                    tag);
            }
        }

        foreach (var tag in data.LabelsTags)
        {
            var normalizedTag = tag.Trim().ToLowerInvariant();

            if (normalizedTag.EndsWith(":gluten-free", StringComparison.Ordinal))
            {
                Add(
                    DietaryClassificationType.GlutenFree,
                    DietaryCompatibilityStatus.Compatible,
                    tag);
            }
            else if (normalizedTag.EndsWith(":lactose-free", StringComparison.Ordinal))
            {
                Add(
                    DietaryClassificationType.LactoseFree,
                    DietaryCompatibilityStatus.Compatible,
                    tag);
            }
        }

        return classifications.Values.ToArray();



        void Add(
            DietaryClassificationType type,
            DietaryCompatibilityStatus status,
            string sourceTag)
        {
            if (classifications.TryGetValue(type, out var existing) &&
                existing.Status == DietaryCompatibilityStatus.NotCompatible)
            {
                return;
            }

            classifications[type] =
                ProductDietaryClassification.Create(
                    productId,
                    type,
                    status,
                    data.SourceName,
                    sourceTag);
        }
    }
}
