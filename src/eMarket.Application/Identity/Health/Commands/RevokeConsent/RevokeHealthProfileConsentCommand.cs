using eMarket.SharedKernel.Results;
using MediatR;

namespace eMarket.Application.Identity.Health.Commands.RevokeConsent;

public sealed record RevokeHealthProfileConsentCommand
    : IRequest<Result<bool>>;
