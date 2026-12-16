
using eMarket.Application.Nutrition.Services;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Nutrition.Queries.SearchNutritionProducts;

public sealed record SearchNutritionProductsQuery(
    NutritionProductSearchCriteria Criteria)
    : IRequest<Result<NutritionProductSearchResponse>>;
