using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.ValueObjects;
using eMarket.Domain.Identity;
using eMarket.Domain.Identity.Entities;
using eMarket.Infrastructure.Persistence;
using eMarket.SharedKernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace eMarket.Infrastructure.Payments.Iyzico;

internal sealed class SubMerchantProvisioningWorker(
    IServiceScopeFactory scopes, ILogger<SubMerchantProvisioningWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (await ProcessNextAsync(stoppingToken)) continue;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                logger.LogError("Provisioning poll failed ({Type})", ex.GetType().Name);
            }
            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }

    internal async Task<bool> ProcessNextAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var gateway = scope.ServiceProvider.GetRequiredService<IIyzicoSubMerchantService>();
        var jobs = db.Set<ProvisioningJob>();
        await using var claimTransaction = await db.Database.BeginTransactionAsync(ct);
        var now = DateTime.UtcNow;
        var job = await jobs.FromSqlInterpolated($"""
                SELECT [BusinessId], [Attempts], [Dispatched], [LastFailure], [NextAttemptUtc], [Version]
                FROM [SubMerchantJobs] WITH (UPDLOCK, READPAST, ROWLOCK)
                WHERE [NextAttemptUtc] <= {now}
                """)
            .OrderBy(j => j.NextAttemptUtc).ThenBy(j => j.BusinessId).FirstOrDefaultAsync(ct);
        if (job == null)
        {
            await claimTransaction.CommitAsync(ct);
            return false;
        }

        var id = job.BusinessId;
        var reconcile = job.Dispatched;
        var version = Guid.NewGuid();
        job.Version = version;
        job.Attempts++;
        job.Dispatched = true;
        job.NextAttemptUtc = DateTime.UtcNow.AddMinutes(3);
        try { await db.SaveChangesAsync(ct); }
        catch (ConcurrencyException) { return false; }
        await claimTransaction.CommitAsync(ct);

        try
        {
            var businessId = BusinessId.Create(id);
            var business = await db.Businesses.Include(b => b.Members).SingleAsync(b => b.Id == businessId, ct);
            if (business.Status != BusinessStatus.Pending && business.Status != BusinessStatus.Active)
                throw new InvalidOperationException("Inactive business");

            if (string.IsNullOrWhiteSpace(business.IyzicoSubMerchantKey))
            {
                // After a crash or timeout, query the stable external ID. Do not repeat a financial side effect.
                var result = reconcile ? await gateway.RetrieveAsync(id, ct) : await gateway.CreateAsync(id, ct);
                if (!result.IsSuccess || string.IsNullOrWhiteSpace(result.SubMerchantKey) ||
                    !string.Equals(result.Status, "SUCCESS", StringComparison.OrdinalIgnoreCase) ||
                    business.SetIyzicoSubMerchant(result.SubMerchantKey, "SUCCESS").IsFailure)
                    throw new InvalidOperationException("Merchant reconciliation required");
            }
            if (business.IsApproved && business.Status == BusinessStatus.Pending && business.Activate().IsFailure)
                throw new InvalidOperationException("Merchant activation failed");

            if (business.Status == BusinessStatus.Active)
            {
                var owner = business.Members.First(m => m.IsActive && m.Role == BusinessRole.Owner);
                if (!await db.UserRoleAssignments.AnyAsync(r => r.UserId == owner.UserId && r.RoleId == UserRole.Seller.Id, ct))
                    db.UserRoleAssignments.Add(new UserRoleAssignment(owner.UserId, UserRole.Seller));
            }
            job.NextAttemptUtc = null;
            job.LastFailure = null;
            job.Version = Guid.NewGuid();
            // The version predicate fences expired claims. Business, role and job commit together.
            await db.SaveChangesAsync(ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            var reason = ex.GetType().Name;
            DateTime? retry = job.Attempts >= 6 ? null : DateTime.UtcNow.AddSeconds(15 * (1 << job.Attempts));
            await jobs.Where(j => j.BusinessId == id && j.Version == version)
                .ExecuteUpdateAsync(set => set.SetProperty(j => j.LastFailure, reason)
                    .SetProperty(j => j.NextAttemptUtc, retry).SetProperty(j => j.Version, Guid.NewGuid()), ct);
            logger.LogError("Provisioning {BusinessId} attempt {Attempt} failed ({Reason}), retry at {Retry}",
                id, job.Attempts, reason, retry);
        }
        return true;
    }
}
