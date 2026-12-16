using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Catalog.Products.Nutrition;
using eMarket.Domain.Identity;
using eMarket.SharedKernel.Results;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Identity.Health.Commands.ManageAllergies;

internal sealed class AddCustomerAllergyCommandHandler
    : IRequestHandler<AddCustomerAllergyCommand, Result<bool>>
{
    private readonly IIdentityDbContext _context;
    private readonly ICurrentUser _currentUser;

    public AddCustomerAllergyCommandHandler(
        IIdentityDbContext context,
        ICurrentUser currentUser)
    {
        _context = context;
        _currentUser = currentUser;
    }

    public async Task<Result<bool>> Handle(
        AddCustomerAllergyCommand request,
        CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;

        if (!_currentUser.IsAuthenticated || userId is null)
        {
            return Result<bool>.Failure(
                CustomerHealthProfileErrors.UserNotAuthenticated);
        }

        if (!Enum.IsDefined(request.Allergen))
        {
            return Result<bool>.Failure(
                CustomerHealthProfileErrors.InvalidAllergen);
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

        profile.AddAllergy(request.Allergen);

        await _context.SaveChangesAsync(cancellationToken);

        return Result<bool>.Success(true);
    }
}
