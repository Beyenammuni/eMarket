using eMarket.Application.Common.IRepositories;
using eMarket.Application.Nutrition.Services;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Common;
using eMarket.Domain.Identity.Health;

namespace eMarket.Application.Nutrition.Recommendations;

public sealed class NutritionRecommendationService(
    IProductRepository productRepository,
    NutritionRecommendationEngine engine)
{
    public async Task<IReadOnlyCollection<NutritionRecommendation>> RecommendAsync(
        CustomerHealthProfile healthProfile,
        int take = 20,
        decimal? maxBudget = null,
        Currency? currency = null,
        CancellationToken cancellationToken = default)
    {
        var candidates = new List<Product>();
        const int pageSize = 100;
        var page = 1;
        int totalCount;

        do
        {
            var (products, count) = await productRepository.SearchNutritionProductsAsync(
                new NutritionProductSearchCriteria(
                    Page: page,
                    PageSize: pageSize,
                    InStockOnly: true,
                    VerifiedOnly: true),
                cancellationToken);

            totalCount = count;
            candidates.AddRange(products.Where(product =>
                !currency.HasValue || product.Price.Currency == currency.Value));

            page++;
        }
        while ((page - 1) * pageSize < totalCount);

        var stockAvailability = await productRepository.GetStockAvailabilityAsync(
            candidates.Select(product => product.Id).ToArray(),
            cancellationToken: cancellationToken);
        var availableProductIds = stockAvailability
            .Where(item => item.VariantId is null && item.AvailableQuantity > 0)
            .Select(item => item.ProductId)
            .ToHashSet();

        var limit = Math.Clamp(take, 1, 50);
        var ranked = engine.Recommend(
            candidates,
            healthProfile,
            maxBudget.HasValue ? 50 : limit,
            availableProductIds);

        if (!maxBudget.HasValue)
            return ranked;

        // Build a set of distinct recommended products whose combined unit
        // prices stay within the customer's budget. Product quantities are one.
        var selected = new List<NutritionRecommendation>();
        decimal remaining = maxBudget.Value;

        foreach (var recommendation in ranked)
        {
            if (recommendation.Price > remaining)
                continue;

            selected.Add(recommendation);
            remaining -= recommendation.Price;

            if (selected.Count >= limit)
                break;
        }

        return selected;
    }
}
