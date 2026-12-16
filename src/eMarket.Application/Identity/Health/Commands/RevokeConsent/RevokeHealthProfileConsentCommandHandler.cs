using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Identity;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Identity.Health.Commands.RevokeConsent;

internal sealed class RevokeHealthProfileConsentCommandHandler
    : IRequestHandler<RevokeHealthProfileConsentCommand, Result<bool>>
{
    private readonly IIdentityDbContext _context;
    private readonly ICurrentUser _currentUser;

    public RevokeHealthProfileConsentCommandHandler(
        IIdentityDbContext context,
        ICurrentUser currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<Result<bool>> Handle(
        RevokeHealthProfileConsentCommand request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;

        if (!_currentUser.IsAuthenticated || userId is null)
        {
            return Result<bool>.Failure(
                CustomerHealthProfileErrors.UserNotAuthenticated);
        }

        var profile = await _context.CustomerHealthProfiles
            .FirstOrDefaultAsync(
                x => x.Id == userId,
                cancellationToken);

        if (profile is null || !profile.HasActiveConsent)
        {
            return Result<bool>.Failure(
                CustomerHealthProfileErrors.ProfileNotFound);
        }

        profile.RevokeConsent();

        await _context.SaveChangesAsync(cancellationToken);

        return Result<bool>.Success(true);
    }
}
