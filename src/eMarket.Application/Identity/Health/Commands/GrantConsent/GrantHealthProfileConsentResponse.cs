namespace eMarket.Application.Identity.Health.Commands.GrantConsent;

public sealed record GrantHealthProfileConsentResponse(
    Guid UserId,
    bool HasActiveConsent,
    string ConsentVersion,
    DateTime ConsentGrantedAt);
