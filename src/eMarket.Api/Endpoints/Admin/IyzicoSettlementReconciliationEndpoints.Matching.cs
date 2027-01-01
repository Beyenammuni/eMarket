using eMarket.Application.Common.Interfaces;
using eMarket.Application.Reports.SettlementReconciliation;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Payments;
using eMarket.Domain.Revenue;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Admin;

public static partial class IyzicoSettlementReconciliationEndpoints
{
    private static string RowIdentity(IyzicoSettlementCsvRow row) =>
        row.TransactionType is "REFUND" or "REFUND_PAYMENT"
            ? $"refund:{NormalizeIdempotencyKey(row.RefundConversationId)}"
            : !string.IsNullOrWhiteSpace(row.PaymentTransactionId)
                ? $"item:{row.PaymentTransactionId}"
                : $"payment:{NormalizeIdempotencyKey(row.ConversationId)}";

    private static SettlementMatchResult Review(string reason) =>
        new("ReviewRequired", null, null, null, null, reason);

    private static bool AmountMatches(IyzicoSettlementCsvRow row, decimal price, decimal paid) =>
        (row.Price.HasValue || row.PaidPrice.HasValue) &&
        (!row.Price.HasValue || row.Price == price) && (!row.PaidPrice.HasValue || row.PaidPrice == paid);

    private static bool ProviderSuccess(IyzicoSettlementCsvRow row) =>
        row.TransactionStatus?.ToUpperInvariant() is null or "SUCCESS" or "SUCCEEDED" or "COMPLETED";

    private static async Task<SettlementMatchResult> MatchRowAsync(
        IyzicoSettlementCsvRow row, IBusinessDbContext db, CancellationToken ct)
    {
        var isRefund = row.TransactionType is "REFUND" or "REFUND_PAYMENT";
        if (!isRefund && row.TransactionType is not ("PAYMENT" or "POSTAUTH"))
            return Review("Unsupported transaction type.");
        PaymentRefund? refund = null;
        SellerPlanRefund? planRefund = null;
        Guid id;
        if (isRefund)
        {
            var key = NormalizeIdempotencyKey(row.RefundConversationId);
            if (key is null) return Review("Refund conversation ID missing.");
            refund = await db.PaymentRefunds.AsNoTracking().FirstOrDefaultAsync(x => x.IdempotencyKey == key, ct);
            planRefund = await db.SellerPlanRefunds.AsNoTracking().FirstOrDefaultAsync(x => x.IdempotencyKey == key, ct);
            if (refund is not null && planRefund is not null) return Review("Ambiguous refund key.");
            if (refund is null && planRefund is null) return Review("Unknown refund conversation ID.");
            if ((refund?.IdempotencyKey ?? planRefund!.IdempotencyKey) != key) return Review("Refund key differs.");
            id = refund?.PaymentId.Value ?? planRefund!.SellerPlanPaymentId;
        }
        else if (row.RefundConversationId is not null || !Guid.TryParse(row.ConversationId, out id) || id == Guid.Empty)
            return Review("Missing or conflicting payment reference.");

        var payment = planRefund is null ? await db.Payments.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == PaymentId.Create(id), ct) : null;
        var plan = refund is null ? await db.SellerPlanPayments.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id, ct) : null;
        if (payment is not null && plan is not null) return Review("Ambiguous payment reference.");
        if (payment is null && plan is null) return Review("Unknown payment reference.");

        var providerId = payment?.ProviderPaymentId ?? plan?.ProviderPaymentId;
        var currency = payment?.Amount.Currency.ToString() ?? plan!.Currency;
        var expected = refund?.Amount ?? planRefund?.Amount ?? payment?.Amount.Amount ?? plan!.Amount;
        SettlementMatchResult Result(string status, string note) =>
            new(status, payment?.Id.Value, plan?.Id, refund?.Id ?? planRefund?.Id, expected, note);

        if (row.ConversationId is not null && (!Guid.TryParse(row.ConversationId, out var supplied) || supplied != id)
            || row.ProviderPaymentId is not null && row.ProviderPaymentId != providerId)
            return Result("Discrepancy", "Payment reference differs.");
        if (!string.Equals(row.Currency, currency, StringComparison.OrdinalIgnoreCase) ||
            (refund?.Currency ?? planRefund?.Currency ?? currency) != currency)
            return Result("Discrepancy", "Currency differs.");

        var price = expected;
        var transaction = refund?.ProviderTransactionId ?? row.PaymentTransactionId;
        Guid? basket = null;
        if (payment?.OrderId is not null)
        {
            if (transaction is null || refund is { ProviderTransactionId: null } ||
                row.PaymentTransactionId is not null && row.PaymentTransactionId != transaction)
                return Result("Discrepancy", "Item transaction missing or inconsistent.");
            var items = payment.GetProviderTransactions();
            var matches = items.Where(x => x?.PaymentTransactionId == transaction).ToArray();
            if (matches.Length != 1 || !Guid.TryParse(matches[0].ItemId, out var itemId) ||
                items.Count(x => Guid.TryParse(x?.ItemId, out var other) && other == itemId) != 1)
                return Result("ReviewRequired", "Unknown or ambiguous provider item.");
            basket = itemId;
            if (!isRefund)
            {
                expected = matches[0].PaidPrice;
                price = matches[0].Price;
            }
        }
        else if (transaction is not null)
            return Result("ReviewRequired", "No independently verifiable item reference for this payment.");

        if (!AmountMatches(row, price, expected))
            return Result("Discrepancy", "Missing or inconsistent transaction amount.");
        if (!ProviderSuccess(row))
            return Result("ProviderMatched", "Provider status requires review.");
        if (string.IsNullOrWhiteSpace(providerId) ||
            payment is not null && (payment.Status != PaymentStatus.Succeeded ||
                !string.Equals(payment.Provider, "iyzico", StringComparison.OrdinalIgnoreCase)) ||
            plan is not null && plan.Status != (isRefund ? "Refunded" : "Paid"))
            return Result("ProviderMatched", "Internal payment success not verified.");
        if (refund is not null && refund.Status != PaymentRefundStatus.Succeeded ||
            planRefund is not null && planRefund.Status != SellerPlanRefundStatus.Succeeded)
            return Result("ProviderMatched", "Refund has not succeeded.");

        Evidence evidence;
        Evidence[]? checkout = null;
        if (plan is not null)
        {
            evidence = new("SellerPlanPayment", id, plan.BusinessId.Value, plan.Amount, plan.Amount,
                PlatformRevenueCategory.SellerProSubscription, $"PRO:SELLER-PLAN-PAYMENT:{id:N}");
        }
        else
        {
            var allocations = payment!.Allocations;
            PaymentAllocation allocation;
            if (payment.PurchaseOrderId is Guid purchaseId)
            {
                var order = await db.SupplierPurchaseOrders.AsNoTracking().FirstOrDefaultAsync(x => x.Id == purchaseId, ct);
                if (order?.PaymentConfirmedAtUtc is null || allocations.Count != 1 || !payment.MatchesPurchaseOrder(order))
                    return Result("ProviderMatched", "Purchase order allocation not verified.");
                allocation = allocations.Single();
                evidence = new("SupplierPurchaseOrder", purchaseId, allocation.BusinessId, allocation.GrossAmount,
                    allocation.CommissionAmount, PlatformRevenueCategory.B2BSupplierCommission,
                    $"B2B:SUPPLIER-PO:{purchaseId:N}");
            }
            else
            {
                var candidates = allocations.Where(a => a.ProviderBasketItemId == basket).ToList();
                if (candidates.Count != 1 || payment.GetCommissionSnapshot().IsFailure)
                    return Result("ProviderMatched", "Original item allocation not verified.");
                allocation = candidates[0];
                var item = payment.GetProviderTransactions().Single(x => x?.PaymentTransactionId == transaction);
                if (item.Price != allocation.GrossAmount || item.PaidPrice != allocation.GrossAmount)
                    return Result("ProviderMatched", "Transaction differs from allocation.");
                // One recognition per commission-bearing order, including multiple orders of the same seller.
                checkout = allocations.GroupBy(a => a.OrderId).Select(group => new Evidence(
                    "Payment", id, group.First().BusinessId, group.Sum(a => a.GrossAmount),
                    group.Sum(a => a.CommissionAmount), PlatformRevenueCategory.B2CMarketplaceCommission,
                    $"B2C:PAYMENT:{id:N}:ORDER:{group.Key:N}")).ToArray();
                evidence = checkout.Single(e => e.Key == $"B2C:PAYMENT:{id:N}:ORDER:{allocation.OrderId:N}");
            }
            if (refund is not null && (!refund.MatchesAllocation(allocation) || refund.Amount > allocation.GrossAmount ||
                refund.PlatformCommissionReversalAmount > allocation.CommissionAmount))
                return Result("ProviderMatched", "Refund allocation or fingerprint differs.");
        }

        var problem = await CheckLedgerAsync(db, evidence, checkout ?? [evidence], currency, providerId, refund, planRefund, ct);
        return problem is null
            ? Result("FinanciallyReconciled", isRefund ? "Refund and ledger verified." : "Payment and ledger verified.")
            : Result("ProviderMatched", problem);
    }

    private sealed record Evidence(string Source, Guid Id, Guid Business, decimal Gross, decimal Revenue,
        PlatformRevenueCategory Category, string Key);

    private static async Task<string?> CheckLedgerAsync(IBusinessDbContext db, Evidence e, Evidence[] expected, string currency,
        string providerId, PaymentRefund? refund, SellerPlanRefund? planRefund, CancellationToken ct)
    {
        bool Matches(Evidence target, PlatformRevenueLedgerEntry entry, decimal gross, decimal revenue, string? reference) =>
            entry.SourceType == target.Source && entry.SourceId == target.Id && entry.Category == target.Category &&
            entry.BusinessId == target.Business && entry.Currency == currency && entry.GrossTransactionAmount == gross &&
            entry.PlatformRevenueAmount == revenue && !string.IsNullOrWhiteSpace(reference) &&
            entry.ProviderReference == reference && string.Equals(entry.Provider, "iyzico", StringComparison.OrdinalIgnoreCase);

        var ledger = db.PlatformRevenueLedgerEntries.AsNoTracking();
        var originals = await ledger.Where(x => x.SourceType == e.Source && x.SourceId == e.Id &&
            x.Kind == PlatformRevenueEntryKind.Recognition).ToListAsync(ct);
        var required = expected.Where(x => x.Revenue > 0).ToDictionary(x => x.Key);
        foreach (var entry in originals)
        {
            if (!required.Remove(entry.IdempotencyKey, out var target) ||
                entry.OriginalEntryId.HasValue || entry.PaymentRefundId.HasValue ||
                !Matches(target, entry, target.Gross, target.Revenue, providerId))
                return "Unexpected or inconsistent recognition.";
        }
        if (required.Count != 0) return "Recognition missing.";

        if (refund is null && planRefund is null) return null;
        var refundId = refund?.Id;
        var key = (refund?.IdempotencyKey ?? planRefund!.IdempotencyKey) + ":LEDGER";
        var reversals = await ledger.Where(x => x.IdempotencyKey == key ||
            (refundId.HasValue && x.PaymentRefundId == refundId)).Take(2).ToListAsync(ct);
        var commission = refund?.PlatformCommissionReversalAmount ?? planRefund!.Amount;
        if (commission == 0) return reversals.Count == 0 ? null : "Unexpected reversal.";
        // SellerPlanRefund uses its own table. Its reversal is keyed by the refund key, never a PaymentRefund FK.
        var original = originals.SingleOrDefault(x => x.IdempotencyKey == e.Key);
        if (original is null || reversals.Count != 1 || reversals[0].Kind != PlatformRevenueEntryKind.Reversal ||
            reversals[0].OriginalEntryId != original.Id || reversals[0].IdempotencyKey != key ||
            reversals[0].PaymentRefundId != refundId ||
            !Matches(e, reversals[0], refund?.Amount ?? planRefund!.Amount, commission,
                refund?.ProviderReference ?? planRefund?.ProviderReference))
            return "Reversal missing, ambiguous or inconsistent.";
        return null;
    }
}
