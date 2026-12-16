
using eMarket.Application.Nutrition.Services;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Nutrition.Queries.SearchNutritionProducts;

internal sealed class SearchNutritionProductsHandler
    : IRequestHandler<
        SearchNutritionProductsQuery,
        Result<NutritionProductSearchResponse>>
{
    private readonly NutritionProductSearchService _searchService;

    public SearchNutritionProductsHandler(
        NutritionProductSearchService searchService)
    {
        _searchService = searchService;
    }

    public async Task<Result<NutritionProductSearchResponse>> Handle(
        SearchNutritionProductsQuery request,
        CancellationToken cancellationToken)
    {
        return await _searchService.SearchAsync(
    request.Criteria,
    cancellationToken);
    }
}
