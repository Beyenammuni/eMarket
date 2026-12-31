using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Payments;
using eMarket.Domain.Sales.Orders;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Infrastructure.Persistence.Repositories;

public sealed class PaymentRepository : IPaymentRepository
{
    private readonly AppDbContext _context;

    public PaymentRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(
        Payment payment,
        CancellationToken cancellationToken = default)
    {
        await _context.Payments.AddAsync(payment, cancellationToken);
    }

    public async Task<Payment?> GetByIdAsync(
        PaymentId id,
        CancellationToken cancellationToken = default)
    {
        return await _context.Payments
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<Payment?> GetByOrderIdAsync(
        Guid orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await _context.Orders
            .AsNoTracking()
            .Where(x => x.Id == OrderId.Create(orderId))
            .Select(x => new { x.Id, x.CheckoutId })
            .FirstOrDefaultAsync(cancellationToken);

        if (order is null)
            return null;

        if (!order.CheckoutId.HasValue)
        {
            return await _context.Payments
                .FirstOrDefaultAsync(x => x.OrderId == orderId, cancellationToken);
        }

        var primaryOrderId = await _context.Orders
            .AsNoTracking()
            .Where(x => x.CheckoutId == order.CheckoutId)
            .OrderBy(x => x.Id)
            .Select(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (primaryOrderId is null)
            return null;

        return await _context.Payments
            .FirstOrDefaultAsync(x => x.OrderId == primaryOrderId.Value, cancellationToken);
    }

    public async Task<Payment?> GetBySubscriptionIdAsync(
        Guid subscriptionId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Payments
            .Where(x => x.SubscriptionId == subscriptionId)
            .OrderByDescending(x => x.CreatedAt)
            .ThenByDescending(x => x.Id)
            .FirstOrDefaultAsync(cancellationToken);
            .FirstOrDefaultAsync(x => x.SubscriptionId == subscriptionId, cancellationToken);
    }

    public async Task<Payment?> GetByProviderPaymentIdAsync(
        string providerPaymentId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Payments
            .FirstOrDefaultAsync(x => x.ProviderPaymentId == providerPaymentId, cancellationToken);
    }
}
