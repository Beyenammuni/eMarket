using eMarket.Application.Nutrition.Recommendations;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Identity.Health.Queries.GetNutritionRecommendations;

public sealed record GetNutritionRecommendationsQuery(int Take = 20)
    : IRequest<Result<IReadOnlyCollection<NutritionRecommendation>>>;
