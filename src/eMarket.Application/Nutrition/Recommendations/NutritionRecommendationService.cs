using eMarket.Application.Common.IRepositories;
using eMarket.Application.Nutrition.Services;
using eMarket.Domain.Identity.Health;

namespace eMarket.Application.Nutrition.Recommendations;

public sealed class NutritionRecommendationService(
    IProductRepository productRepository,
    NutritionRecommendationEngine engine)
{
    public async Task<IReadOnlyCollection<NutritionRecommendation>> RecommendAsync(
        CustomerHealthProfile healthProfile,
        int take = 20,
        CancellationToken cancellationToken = default)
    {
        var (products, _) = await productRepository.SearchNutritionProductsAsync(
            new NutritionProductSearchCriteria(
                Page: 1,
                PageSize: 100,
                InStockOnly: true,
                VerifiedOnly: true),
            cancellationToken);

        return engine.Recommend(products, healthProfile, take);
    }
}
