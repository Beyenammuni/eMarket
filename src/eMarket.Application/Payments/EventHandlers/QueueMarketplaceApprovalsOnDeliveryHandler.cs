using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Payments;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders.Events;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace eMarket.Application.Sales.Payments.EventHandlers;

/// <summary>
/// Queues one durable approval record per paid iyzico basket item only after
/// the complete order has reached Delivered.
/// </summary>
public sealed class QueueMarketplaceApprovalsOnDeliveryHandler
    : INotificationHandler<OrderStatusChangedDomainEvent>
{
    private readonly IBusinessDbContext _db;
    private readonly ILogger<QueueMarketplaceApprovalsOnDeliveryHandler> _logger;

    public QueueMarketplaceApprovalsOnDeliveryHandler(
        IBusinessDbContext db,
        ILogger<QueueMarketplaceApprovalsOnDeliveryHandler> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task Handle(
        OrderStatusChangedDomainEvent notification,
        CancellationToken cancellationToken)
    {
        if (notification.Status != OrderStatus.Delivered)
            return;

        var payment = await _db.Payments
            .SingleOrDefaultAsync(
                x => x.OrderId == notification.OrderId.Value,
                cancellationToken);

        if (payment is null || payment.Status != PaymentStatus.Succeeded)
        {
            _logger.LogWarning(
                "Marketplace approval was not queued because delivered order {OrderId} has no successful payment.",
                notification.OrderId.Value);
            return;
        }

        var transactions = payment.GetProviderTransactions();
        if (transactions.Count == 0)
        {
            _logger.LogWarning(
                "Marketplace approval was not queued because payment {PaymentId} has no item transaction references.",
                payment.Id.Value);
            return;
        }

        var transactionIds = transactions
            .Select(x => x.PaymentTransactionId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        var existingIds = await _db.MarketplaceItemApprovals
            .Where(x => transactionIds.Contains(x.PaymentTransactionId))
            .Select(x => x.PaymentTransactionId)
            .ToListAsync(cancellationToken);

        var existing = existingIds.ToHashSet(StringComparer.Ordinal);
        var now = DateTime.UtcNow;
        var queued = 0;

        foreach (var transaction in transactions)
        {
            if (existing.Contains(transaction.PaymentTransactionId))
                continue;

            _db.MarketplaceItemApprovals.Add(
                MarketplaceItemApproval.CreatePending(
                    payment.Id.Value,
                    transaction.ItemId,
                    transaction.PaymentTransactionId,
                    payment.Id.Value.ToString(),
                    now));
            existing.Add(transaction.PaymentTransactionId);
            queued++;
        }

        if (queued > 0)
        {
            await _db.SaveChangesAsync(cancellationToken);
            _logger.LogInformation(
                "Queued {Count} iyzico Marketplace item approval(s) for delivered order {OrderId}.",
                queued,
                notification.OrderId.Value);
        }
    }
}
