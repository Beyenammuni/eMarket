namespace eMarket.Application.Identity.Auth.Commands.Login;

// Exposes assigned roles so clients can select a permitted workspace without decoding JWT claims.
public sealed record LoginResponse(
    Guid UserId,
    string Email,
    string AccessToken,
    string RefreshToken,
    IReadOnlyList<string> Roles);
