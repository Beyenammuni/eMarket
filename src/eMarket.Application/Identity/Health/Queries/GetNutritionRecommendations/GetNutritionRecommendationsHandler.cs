using eMarket.Application.Common.Interfaces;
using eMarket.Application.Nutrition.Recommendations;
using eMarket.Domain.Identity;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Identity.Health.Queries.GetNutritionRecommendations;

internal sealed class GetNutritionRecommendationsHandler(
    IIdentityDbContext identityContext,
    ICurrentUser currentUser,
    NutritionRecommendationService recommendationService)
    : IRequestHandler<
        GetNutritionRecommendationsQuery,
        Result<IReadOnlyCollection<NutritionRecommendation>>>
{
    public async Task<Result<IReadOnlyCollection<NutritionRecommendation>>> Handle(
        GetNutritionRecommendationsQuery request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserId;
        if (!currentUser.IsAuthenticated || userId is null)
        {
            return Result<IReadOnlyCollection<NutritionRecommendation>>.Failure(
                CustomerHealthProfileErrors.UserNotAuthenticated);
        }

        var profile = await identityContext.CustomerHealthProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == userId, cancellationToken);

        if (profile is null)
        {
            return Result<IReadOnlyCollection<NutritionRecommendation>>.Failure(
                CustomerHealthProfileErrors.ProfileNotFound);
        }

        if (!profile.HasActiveConsent)
        {
            return Result<IReadOnlyCollection<NutritionRecommendation>>.Failure(
                CustomerHealthProfileErrors.ConsentRequired);
        }

        var recommendations = await recommendationService.RecommendAsync(
            profile,
            request.Take,
            cancellationToken);

        return Result<IReadOnlyCollection<NutritionRecommendation>>.Success(
            recommendations);
    }
}
