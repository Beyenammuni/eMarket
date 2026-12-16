using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Identity;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Identity.Health.Queries.GetCustomerHealthProfile;

internal sealed class GetCustomerHealthProfileQueryHandler
    : IRequestHandler<
        GetCustomerHealthProfileQuery,
        Result<CustomerHealthProfileResponse>>
{
    private readonly IIdentityDbContext _context;
    private readonly ICurrentUser _currentUser;

    public GetCustomerHealthProfileQueryHandler(
        IIdentityDbContext context,
        ICurrentUser currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<Result<CustomerHealthProfileResponse>> Handle(
        GetCustomerHealthProfileQuery request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;

        if (!_currentUser.IsAuthenticated || userId is null)
        {
            return Result<CustomerHealthProfileResponse>.Failure(
                CustomerHealthProfileErrors.UserNotAuthenticated);
        }

        var profile = await _context.CustomerHealthProfiles
            .AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == userId,
                cancellationToken);

        if (profile is null)
        {
            return Result<CustomerHealthProfileResponse>.Failure(
                CustomerHealthProfileErrors.ProfileNotFound);
        }

        var response = new CustomerHealthProfileResponse(
            profile.Id.Value,
            profile.HasActiveConsent,
            profile.ConsentVersion,
            profile.ConsentGrantedAt,
            profile.ConsentRevokedAt,
            profile.Allergies.Select(x => x.Allergen).ToArray(),
            profile.DietaryPreferences.ToArray(),
            profile.NutritionGoals.ToArray(),
            profile.CreatedAt,
            profile.UpdatedAt);

        return Result<CustomerHealthProfileResponse>.Success(response);
    }
}
