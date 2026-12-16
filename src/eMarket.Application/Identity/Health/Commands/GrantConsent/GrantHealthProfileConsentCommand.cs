using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Identity.Health.Commands.GrantConsent;

public sealed record GrantHealthProfileConsentCommand(
    string ConsentVersion)
    : IRequest<Result<GrantHealthProfileConsentResponse>>;
