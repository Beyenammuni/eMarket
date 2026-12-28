using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Businesses;
using eMarket.Domain.Identity;
using eMarket.Domain.Sales.Orders;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Infrastructure.Persistence.Repositories;

public sealed class OrderRepository : IOrderRepository
{
    private readonly AppDbContext _context;

    public OrderRepository(AppDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(
        Order order,
        CancellationToken cancellationToken = default)
    {
        await _context.Orders.AddAsync(order, cancellationToken);
    }

    public async Task<Order?> GetByIdAsync(
        OrderId id,
        CancellationToken cancellationToken = default)
    {
        return await _context.Orders
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<Order?> GetByIdWithItemsAsync(
        OrderId id,
        CancellationToken cancellationToken = default)
    {
        return await _context.Orders
            .Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == id, cancellationToken);
    }

    public async Task<List<Order>> GetByCheckoutIdWithItemsAsync(
        Guid checkoutId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Orders
            .Include(x => x.Items)
            .Where(x => x.CheckoutId == checkoutId)
            .OrderBy(x => x.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<Guid>> GetExpiredPendingOrderIdsAsync(
        DateTime createdBeforeUtc,
        CancellationToken cancellationToken = default)
    {
        // Query Orders rather than Payments: this includes orders that never
        // received a Payment row/session (including subscription-generated
        // orders) and cannot be blocked by unrelated B2B payment records.
        // Return every candidate ID; the worker processes the full result so
        // unresolved old checkouts cannot starve newer expired orders.
        return await _context.Orders
            .AsNoTracking()
            .Where(x =>
                x.Status == OrderStatus.PendingPayment &&
                !x.StockReleased &&
                x.CreatedAt <= createdBeforeUtc)
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .Select(x => x.Id.Value)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<Order>> GetByUserIdAsync(
        UserId userId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Orders
            .AsNoTracking()
            .Include(x => x.Items)
            .Where(x => x.UserId == userId)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<List<Order>> GetByBusinessIdAsync(
        Guid businessId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Orders
            .AsNoTracking()
            .Include(x => x.Items)
            .Where(x => x.BusinessId == businessId)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> HasActiveOrdersAsync(
        Guid branchId,
        CancellationToken cancellationToken = default)
    {
        var id = BranchId.Create(branchId);

        return await _context.Orders.AnyAsync(
            x => x.BranchId == id &&
                 (x.Status == OrderStatus.PendingPayment ||
                  x.Status == OrderStatus.Paid ||
                  x.Status == OrderStatus.Processing),
            cancellationToken);
    }
}
