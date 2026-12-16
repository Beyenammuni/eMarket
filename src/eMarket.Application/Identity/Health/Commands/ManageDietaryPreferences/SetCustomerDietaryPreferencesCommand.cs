using eMarket.Domain.Identity.Health;
using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Identity.Health.Commands.ManageDietaryPreferences;

public sealed record SetCustomerDietaryPreferencesCommand(
    IReadOnlyCollection<DietaryPreference> Preferences)
    : IRequest<Result<bool>>;
