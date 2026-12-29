using eMarket.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Identity.Auth.Commands;

internal static class SessionRevocation
{
    public static Task<int> EndAsync(IIdentityDbContext db, Guid sessionId, CancellationToken ct)
        => db.RefreshTokens.Where(x => x.Id == sessionId && x.SessionId == sessionId && x.SessionRevokedAt == null)
            .ExecuteUpdateAsync(set => set.SetProperty(x => x.SessionRevokedAt, DateTime.UtcNow), ct);
}
