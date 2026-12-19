using System.Data;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.AI;
using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Infrastructure.Services;

public sealed class SqlMerchantAiUsageQuota(AppDbContext db)
    : IMerchantAiUsageQuota
{
    public async Task<bool> TryAcquireAsync(
        Guid userId,
        int limit,
        TimeSpan window,
        CancellationToken cancellationToken = default)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("User ID is required.", nameof(userId));
        if (limit <= 0 || window <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(limit));

        var now = DateTime.UtcNow;
        var cutoff = now.Subtract(window);

        // Keep only one day of per-user request events to bound storage growth.
        await db.Set<MerchantAiUsageEvent>()
            .Where(x => x.UserId == userId && x.CreatedAtUtc <= now.AddDays(-1))
            .ExecuteDeleteAsync(cancellationToken);

        // Serializable range locking makes this quota shared across all API instances
        // using the same SQL Server database; the composite index supports the range lock.
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        var usage = await db.Set<MerchantAiUsageEvent>()
            .Where(x => x.UserId == userId && x.CreatedAtUtc > cutoff)
            .CountAsync(cancellationToken);

        if (usage >= limit)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        db.Set<MerchantAiUsageEvent>().Add(
            MerchantAiUsageEvent.Create(userId, now));

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }
}
