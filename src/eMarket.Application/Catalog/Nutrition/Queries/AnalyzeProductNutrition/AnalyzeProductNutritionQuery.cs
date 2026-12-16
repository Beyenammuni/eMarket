using eMarket.Application.Nutrition.Services;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Catalog.Nutrition.Queries.AnalyzeProductNutrition;

public sealed record AnalyzeProductNutritionQuery(Guid ProductId)
    : IRequest<Result<ProductNutritionAnalysisResult>>;
