using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Payments;
using eMarket.Domain.Procurement;
using eMarket.Domain.Revenue;
using eMarket.Domain.Sales.Orders;
using eMarket.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Application.Sales.Payments.Services;

public sealed record RefundReservation(Payment Payment, PaymentRefund Refund,
    PlatformRevenueLedgerEntry? Recognition, bool Replay)
{
    private static readonly Error Reconcile = new("Refund.ReconciliationRequired",
        "The original allocation or refund history could not be verified. Reconcile before refunding.");

    // A null transaction denotes an amount-based purchase order refund.
    public static async Task<Result<RefundReservation>> ReserveAsync(IBusinessDbContext db,
        Guid reference, string? transaction, decimal amount, string key, CancellationToken ct)
    {
        Result<RefundReservation>? result = null;
        await db.ExecuteInSerializableTransactionAsync(async token =>
        {
            result = await ReserveInsideTransactionAsync(db, reference, transaction, amount, key, token);
        }, ct);
        return result ?? throw new InvalidOperationException("Refund reservation was not evaluated.");
    }

    private static async Task<Result<RefundReservation>> ReserveInsideTransactionAsync(IBusinessDbContext db,
        Guid reference, string? transaction, decimal amount, string key, CancellationToken ct)
    {
        SupplierPurchaseOrder? purchase = null;
        Payment? payment;
        if (transaction is null)
        {
            purchase = await db.SupplierPurchaseOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == reference, ct);
            if (purchase is null) return Fail("Refund.NotFound", "Purchase order not found.");
            var candidates = await db.Payments.AsNoTracking()
                .Where(x => x.PurchaseOrderId == reference && x.Status == PaymentStatus.Succeeded)
                .Take(2).ToListAsync(ct);
            if (candidates.Count != 1 || !purchase.PaymentConfirmedAtUtc.HasValue ||
                purchase.Status != SupplierPurchaseOrderStatus.Received ||
                !candidates[0].MatchesPurchaseOrder(purchase))
                return Result<RefundReservation>.Failure(Reconcile);
            payment = candidates[0];
        }
        else
        {
            payment = await db.Payments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == PaymentId.Create(reference), ct);
            if (payment is null) return Fail("Refund.NotFound", "Payment not found.");
            if (!payment.OrderId.HasValue || payment.PurchaseOrderId.HasValue || payment.SubscriptionId.HasValue ||
                transaction != transaction.Trim())
                return Result<RefundReservation>.Failure(Reconcile);
        }

        if (payment.Status != PaymentStatus.Succeeded || string.IsNullOrWhiteSpace(payment.ProviderPaymentId) ||
            !string.Equals(payment.Provider, "iyzico", StringComparison.OrdinalIgnoreCase))
            return Result<RefundReservation>.Failure(Reconcile);

        var currency = payment.Amount.Currency.ToString();
        var existing = await db.PaymentRefunds.AsNoTracking().FirstOrDefaultAsync(x => x.IdempotencyKey == key, ct);
        if (existing is not null)
        {
            if (existing.PaymentId != payment.Id || existing.Amount != amount ||
                existing.ProviderTransactionId != transaction || existing.Currency != currency)
                return Fail("Refund.KeyConflict", "This idempotency key belongs to another refund.");
        }

        var source = purchase is null ? "Payment" : "SupplierPurchaseOrder";
        var category = purchase is null ? PlatformRevenueCategory.B2CMarketplaceCommission :
            PlatformRevenueCategory.B2BSupplierCommission;
        if (existing is null && await db.PlatformRevenueLedgerEntries.AnyAsync(x => x.IdempotencyKey == key + ":LEDGER", ct))
            return Result<RefundReservation>.Failure(Reconcile);

        var history = await db.PaymentRefunds.AsNoTracking()
            .Where(x => x.PaymentId == payment.Id && x.Status != PaymentRefundStatus.Failed).ToListAsync(ct);
        if (history.Any(x => x.Currency != currency ||
                x.Status is not (PaymentRefundStatus.Succeeded or PaymentRefundStatus.Pending)))
            return Result<RefundReservation>.Failure(Reconcile);

        if (payment.Allocations.Count == 0)
            return Result<RefundReservation>.Failure(Reconcile);

        PaymentAllocation allocation;
        decimal gross, commission, orderGross, orderCommission;
        Guid businessId;
        string recognitionKey;
        IEnumerable<PaymentRefund> orderHistory;
        if (purchase is not null)
        {
            if (payment.Allocations.Count != 1)
                return Result<RefundReservation>.Failure(Reconcile);
            allocation = payment.Allocations.Single();
            if (history.Any(x => x.ProviderTransactionId is not null || !x.MatchesAllocation(allocation)))
                return Result<RefundReservation>.Failure(Reconcile);
            gross = orderGross = allocation.GrossAmount;
            commission = orderCommission = allocation.CommissionAmount;
            businessId = allocation.BusinessId;
            recognitionKey = $"B2B:SUPPLIER-PO:{purchase.Id:N}";
            orderHistory = history;
        }
        else
        {
            var lines = await ResolveTransactionsAsync(db, payment, ct);
            if (lines is null || !lines.TryGetValue(transaction!, out var line) ||
                history.Any(x => x.ProviderTransactionId is null || !lines.TryGetValue(x.ProviderTransactionId, out var prior) ||
                    !payment.Allocations.Any(a => a.Matches(payment.Id, prior) && x.MatchesAllocation(a))))
                return Result<RefundReservation>.Failure(Reconcile);
            allocation = payment.Allocations.Single(a => a.Matches(payment.Id, line));
            gross = allocation.GrossAmount;
            commission = allocation.CommissionAmount;
            businessId = allocation.BusinessId;
            recognitionKey = $"B2C:PAYMENT:{payment.Id.Value:N}:ORDER:{line.OrderId:N}";
            var orderLines = lines.Values.Where(x => x.OrderId == line.OrderId).ToArray();
            orderGross = orderLines.Sum(x => x.GrossAmount);
            orderCommission = orderLines.Sum(x => x.CommissionAmount);
            orderHistory = history.Where(x => lines[x.ProviderTransactionId!].OrderId == line.OrderId);
        }

        if (existing is not null)
            return existing.MatchesAllocation(allocation)
                ? Result<RefundReservation>.Success(new(payment, existing, null, true))
                : Fail("Refund.KeyConflict", "Refund fingerprint does not match the allocation.");

        var recognition = await db.PlatformRevenueLedgerEntries.AsNoTracking()
            .SingleOrDefaultAsync(x => x.IdempotencyKey == recognitionKey, ct);
        if ((orderCommission > 0m && recognition is null) ||
            recognition is not null && (recognition.SourceId != reference || recognition.SourceType != source ||
                recognition.Kind != PlatformRevenueEntryKind.Recognition || recognition.OriginalEntryId.HasValue ||
                recognition.Category != category || recognition.BusinessId != businessId ||
                recognition.Currency != currency || recognition.GrossTransactionAmount != orderGross ||
                recognition.PlatformRevenueAmount != orderCommission ||
                !string.Equals(recognition.Provider, payment.Provider, StringComparison.OrdinalIgnoreCase) ||
                recognition.ProviderReference != payment.ProviderPaymentId))
            return Result<RefundReservation>.Failure(Reconcile);

        var related = orderHistory.ToList();
        if (!await HistoryMatchesLedgerAsync(db, related, recognition, ct))
            return Result<RefundReservation>.Failure(Reconcile);

        var itemHistory = related.Where(x => x.AllocationId == allocation.Id).ToList();
        if (itemHistory.Any(x => x.Status == PaymentRefundStatus.Pending))
            return Fail("Refund.ReconciliationRequired", "A refund on this allocation is pending reconciliation.");

        // Pending reservations consume capacity but never advance the completed rounding target.
        var completed = itemHistory.Where(x => x.Status == PaymentRefundStatus.Succeeded).ToList();
        var refunded = completed.Sum(x => x.Amount);
        var reversed = completed.Sum(x => x.PlatformCommissionReversalAmount);
        if (amount > gross - refunded || amount > orderGross - related.Sum(x => x.Amount) ||
            amount > payment.Amount.Amount - history.Sum(x => x.Amount))
            return Fail("Refund.ExceedsBalance", "Refund exceeds the remaining refundable balance.");

        decimal reversal;
        try
        {
            reversal = CommissionRefundCalculation.Calculate(gross, commission, refunded, reversed, amount);
        }
        catch (Exception ex) when (ex is ArgumentOutOfRangeException or InvalidOperationException)
        {
            return Result<RefundReservation>.Failure(Reconcile);
        }
        if (reversal > orderCommission - related.Sum(x => x.PlatformCommissionReversalAmount) ||
            reversal > payment.PlatformCommissionAmount.Amount - history.Sum(x => x.PlatformCommissionReversalAmount))
            return Result<RefundReservation>.Failure(Reconcile);

        var refund = PaymentRefund.Reserve(allocation, amount, reversal, key,
            DateTime.UtcNow, transaction);
        db.PaymentRefunds.Add(refund);
        await db.SaveChangesAsync(ct);
        return Result<RefundReservation>.Success(new(payment, refund, recognition, false));
    }

    private static Result<RefundReservation> Fail(string code, string message) =>
        Result<RefundReservation>.Failure(new Error(code, message));

    private static async Task<Dictionary<string, CommissionSnapshotLine>?> ResolveTransactionsAsync(
        IBusinessDbContext db, Payment payment, CancellationToken ct)
    {
        var primaryId = OrderId.Create(payment.OrderId!.Value);
        var primary = await db.Orders.AsNoTracking().Include(x => x.Items)
            .FirstOrDefaultAsync(x => x.Id == primaryId, ct);
        if (primary is null) return null;
        var orders = primary.CheckoutId.HasValue
            ? await db.Orders.AsNoTracking().Include(x => x.Items)
                .Where(x => x.CheckoutId == primary.CheckoutId).ToListAsync(ct)
            : new List<Order> { primary };
        if (orders.Any(x => x.UserId != primary.UserId) ||
            CommissionSnapshotOrderAllocation.Create(payment, orders).IsFailure)
            return null;

        // Snapshot validation binds (OrderId, OrderItemId), business, currency, gross,
        // seller share and commission. Never choose between repeated basket IDs by price or position.
        var byBasket = new Dictionary<Guid, CommissionSnapshotLine>();
        foreach (var line in payment.GetCommissionSnapshot().Value!)
            if (line.GrossAmount > 0m && !byBasket.TryAdd(line.ProviderBasketItemId, line))
                return null;

        var result = new Dictionary<string, CommissionSnapshotLine>(StringComparer.Ordinal);
        foreach (var tx in payment.GetProviderTransactions())
        {
            if (tx is null || !Guid.TryParse(tx.ItemId, out var basketId) ||
                !byBasket.Remove(basketId, out var line) || tx.Price != line.GrossAmount ||
                tx.PaidPrice != line.GrossAmount || string.IsNullOrWhiteSpace(tx.PaymentTransactionId) ||
                !result.TryAdd(tx.PaymentTransactionId, line))
                return null;
        }
        return byBasket.Count == 0 ? result : null;
    }

    private static async Task<bool> HistoryMatchesLedgerAsync(IBusinessDbContext db, List<PaymentRefund> history,
        PlatformRevenueLedgerEntry? recognition, CancellationToken ct)
    {
        var expected = history.Where(x => x.Status == PaymentRefundStatus.Succeeded &&
            x.PlatformCommissionReversalAmount > 0m).ToDictionary(x => x.IdempotencyKey + ":LEDGER");
        if (recognition is null) return expected.Count == 0;
        var entries = await db.PlatformRevenueLedgerEntries.AsNoTracking()
            .Where(x => x.OriginalEntryId == recognition.Id).ToListAsync(ct);
        foreach (var entry in entries)
        {
            if (entry.Kind != PlatformRevenueEntryKind.Reversal ||
                !expected.Remove(entry.IdempotencyKey, out var refund) ||
                entry.PaymentRefundId != refund.Id || entry.SourceId != recognition.SourceId || entry.SourceType != recognition.SourceType ||
                entry.BusinessId != recognition.BusinessId || entry.Category != recognition.Category ||
                entry.Currency != refund.Currency || entry.GrossTransactionAmount != refund.Amount ||
                entry.PlatformRevenueAmount != refund.PlatformCommissionReversalAmount)
                return false;
        }
        return expected.Count == 0;
    }
}
