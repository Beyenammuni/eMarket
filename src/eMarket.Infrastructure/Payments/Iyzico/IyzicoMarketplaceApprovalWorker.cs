using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace eMarket.Infrastructure.Payments.Iyzico;

/// <summary>
/// Executes durable approval jobs. Only Pending records are claimed. Processing
/// records are never replayed after a crash because iyzico may have accepted the
/// request before the process lost its response.
/// </summary>
public sealed class IyzicoMarketplaceApprovalWorker : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(20);
    private const int BatchSize = 25;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<IyzicoMarketplaceApprovalWorker> _logger;

    public IyzicoMarketplaceApprovalWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<IyzicoMarketplaceApprovalWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(PollInterval);
        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessPendingAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception exception)
                {
                    _logger.LogError(exception, "Marketplace approval polling failed; the worker will retry on the next interval.");
                }

                if (!await timer.WaitForNextTickAsync(stoppingToken))
                    break;
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Expected during shutdown.
        }
    }

    private async Task ProcessPendingAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IBusinessDbContext>();
        var gateway = scope.ServiceProvider.GetRequiredService<IIyzicoMarketplaceApprovalGateway>();

        var ids = await db.MarketplaceItemApprovals
            .AsNoTracking()
            .Where(x => x.Status == MarketplaceItemApprovalStatus.Pending)
            .OrderBy(x => x.CreatedAtUtc)
            .Select(x => x.Id)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        foreach (var id in ids)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Atomic compare-and-set: concurrent workers can only claim once.
            var claimed = await db.MarketplaceItemApprovals
                .Where(x => x.Id == id && x.Status == MarketplaceItemApprovalStatus.Pending)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(x => x.Status, MarketplaceItemApprovalStatus.Processing)
                        .SetProperty(x => x.AttemptCount, x => x.AttemptCount + 1)
                        .SetProperty(x => x.UpdatedAtUtc, DateTime.UtcNow),
                    cancellationToken);

            if (claimed == 0)
                continue;

            var record = await db.MarketplaceItemApprovals
                .SingleAsync(x => x.Id == id, cancellationToken);

            MarketplaceApprovalResult result;
            try
            {
                result = await gateway.ApproveItemAsync(
                    record.PaymentTransactionId,
                    record.ConversationId,
                    cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Leave Processing. Never replay a possibly accepted provider request.
                throw;
            }
            catch (Exception exception)
            {
                _logger.LogError(
                    exception,
                    "Marketplace approval {ApprovalId} has an unknown outcome; it will not be retried automatically.",
                    record.Id);
                record.MarkUnknown("WorkerException: provider outcome requires reconciliation.", DateTime.UtcNow);
                await db.SaveChangesAsync(cancellationToken);
                continue;
            }

            var completedAt = DateTime.UtcNow;
            if (result.IsSuccess)
                record.MarkSucceeded(completedAt);
            else if (result.IsUnknown)
                record.MarkUnknown(result.Error, completedAt);
            else
                record.MarkFailed(result.Error, completedAt);

            // If persistence fails after the provider call, the database remains
            // Processing and therefore cannot trigger an unsafe automatic replay.
            await db.SaveChangesAsync(cancellationToken);
        }
    }
}
