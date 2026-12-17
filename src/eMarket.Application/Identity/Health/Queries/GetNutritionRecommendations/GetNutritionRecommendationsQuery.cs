using eMarket.Application.Nutrition.Recommendations;
using eMarket.Domain.Common;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Identity.Health.Queries.GetNutritionRecommendations;

public sealed record GetNutritionRecommendationsQuery(
    int Take = 20,
    decimal? MaxBudget = null,
    Currency? Currency = null)
    : IRequest<Result<IReadOnlyCollection<NutritionRecommendation>>>;
