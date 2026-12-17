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
                !maxBudget.HasValue ||
                (currency.HasValue &&
                 product.Price.Currency == currency.Value &&
                 product.Price.Amount <= maxBudget.Value)));

            page++;
        }
        while ((page - 1) * pageSize < totalCount);

        return engine.Recommend(candidates, healthProfile, take);
    }
}
