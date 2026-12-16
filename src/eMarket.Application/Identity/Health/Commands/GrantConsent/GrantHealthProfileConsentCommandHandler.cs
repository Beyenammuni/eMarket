using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Identity;
using eMarket.Domain.Identity.Health;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Identity.Health.Commands.GrantConsent;

internal sealed class GrantHealthProfileConsentCommandHandler
    : IRequestHandler<
        GrantHealthProfileConsentCommand,
        Result<GrantHealthProfileConsentResponse>>
{
    private readonly IIdentityDbContext _context;
    private readonly ICurrentUser _currentUser;

    public GrantHealthProfileConsentCommandHandler(
        IIdentityDbContext context,
        ICurrentUser currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<Result<GrantHealthProfileConsentResponse>> Handle(
        GrantHealthProfileConsentCommand request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;

        if (!_currentUser.IsAuthenticated || userId is null)
        {
            return Result<GrantHealthProfileConsentResponse>.Failure(
                CustomerHealthProfileErrors.UserNotAuthenticated);
        }

        var consentVersion = request.ConsentVersion?.Trim();

        if (string.IsNullOrWhiteSpace(consentVersion) ||
            consentVersion.Length > 30)
        {
            return Result<GrantHealthProfileConsentResponse>.Failure(
                CustomerHealthProfileErrors.InvalidConsentVersion);
        }

        var profile = await _context.CustomerHealthProfiles
            .FirstOrDefaultAsync(
                x => x.Id == userId,
                cancellationToken);

        if (profile is null)
        {
            profile = CustomerHealthProfile.Create(userId);

            await _context.CustomerHealthProfiles.AddAsync(
                profile,
                cancellationToken);
        }

        profile.GrantConsent(consentVersion);

        await _context.SaveChangesAsync(cancellationToken);

        return Result<GrantHealthProfileConsentResponse>.Success(
            new GrantHealthProfileConsentResponse(
                profile.Id.Value,
                profile.HasActiveConsent,
                profile.ConsentVersion!,
                profile.ConsentGrantedAt!.Value));
    }
}
