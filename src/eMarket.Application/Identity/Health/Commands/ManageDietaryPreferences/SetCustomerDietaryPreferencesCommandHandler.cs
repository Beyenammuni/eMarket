using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Identity;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Identity.Health.Commands.ManageDietaryPreferences;

internal sealed class SetCustomerDietaryPreferencesCommandHandler
    : IRequestHandler<
        SetCustomerDietaryPreferencesCommand,
        Result<bool>>
{
    private readonly IIdentityDbContext _context;
    private readonly ICurrentUser _currentUser;

    public SetCustomerDietaryPreferencesCommandHandler(
        IIdentityDbContext context,
        ICurrentUser currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<Result<bool>> Handle(
        SetCustomerDietaryPreferencesCommand request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;

        if (!_currentUser.IsAuthenticated || userId is null)
        {
            return Result<bool>.Failure(
                CustomerHealthProfileErrors.UserNotAuthenticated);
        }

        if (request.Preferences is null ||
            request.Preferences.Any(x => !Enum.IsDefined(x)))
        {
            return Result<bool>.Failure(
                CustomerHealthProfileErrors.InvalidDietaryPreference);
        }

        var profile = await _context.CustomerHealthProfiles
            .FirstOrDefaultAsync(
                x => x.Id == userId,
                cancellationToken);

        if (profile is null)
        {
            return Result<bool>.Failure(
                CustomerHealthProfileErrors.ProfileNotFound);
        }

        if (!profile.HasActiveConsent)
        {
            return Result<bool>.Failure(
                CustomerHealthProfileErrors.ConsentRequired);
        }

        profile.SetDietaryPreferences(request.Preferences);

        await _context.SaveChangesAsync(cancellationToken);

        return Result<bool>.Success(true);
    }
}
