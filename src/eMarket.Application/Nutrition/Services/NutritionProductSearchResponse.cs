
namespace eMarket.Application.Nutrition.Services;

public sealed record NutritionProductSearchResponse(
    IReadOnlyCollection<NutritionProductSearchResult> Items,
    int TotalCount,
    int Page,
    int PageSize);
