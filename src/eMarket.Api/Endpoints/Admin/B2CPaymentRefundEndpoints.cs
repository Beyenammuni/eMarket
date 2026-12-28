using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Payments;
using eMarket.Domain.Revenue;
using eMarket.Domain.Sales.Orders;
using eMarket.SharedKernel.Constants;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Admin;

public static class B2CPaymentRefundEndpoints
{
    public static IEndpointRouteBuilder MapB2CPaymentRefundEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/b2c/payments/{paymentId:guid}/refunds", async Task<IResult> (
            Guid paymentId,
            CreateB2CPaymentRefundRequest request,
            HttpContext httpContext,
            ICurrentUser currentUser,
            IBusinessDbContext db,
            IPaymentGateway gateway,
            CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (!currentUser.IsInRole(Roles.Admin) && !currentUser.IsInRole(Roles.SuperAdmin))
                return Results.Forbid();
            if (paymentId == Guid.Empty ||
                request.Amount <= 0 ||
                request.Amount != decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero) ||
                string.IsNullOrWhiteSpace(request.ProviderTransactionId) ||
                request.ProviderTransactionId.Length > 100 ||
                !Guid.TryParse(request.IdempotencyKey, out var parsedKey))
            {
                return Results.BadRequest(new
                {
                    Error = "A positive two-decimal refund amount, provider transaction ID and GUID idempotency key are required."
                });
            }

            var payment = await db.Payments
                .FirstOrDefaultAsync(x => x.Id == PaymentId.Create(paymentId), ct);
            if (payment is null)
                return Results.NotFound();
            if (payment.OrderId is null ||
                payment.PurchaseOrderId.HasValue ||
                payment.Status != PaymentStatus.Succeeded ||
                !string.Equals(payment.Provider, "iyzico", StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(payment.ProviderPaymentId))
            {
                return Results.Conflict(new
                {
                    Error = "A provider-confirmed B2C order payment is required."
                });
            }

            var transaction = payment.GetProviderTransactions()
                .SingleOrDefault(x => string.Equals(
                    x.PaymentTransactionId,
                    request.ProviderTransactionId,
                    StringComparison.Ordinal));
            if (transaction is null)
            {
                return Results.Conflict(new
                {
                    Error = "The iyzico item transaction was not persisted for this payment. Item-level refund is disabled for this legacy payment."
                });
            }

            var primaryOrder = await db.Orders
                .AsNoTracking()
                .Include(order => order.Items)
                .FirstOrDefaultAsync(order => order.Id == OrderId.Create(payment.OrderId.Value), ct);

            if (primaryOrder is null)
                return Results.Conflict(new { Error = "The order associated with this payment could not be found." });

            var checkoutOrders = primaryOrder.CheckoutId.HasValue
                ? await db.Orders
                    .AsNoTracking()
                    .Include(order => order.Items)
                    .Where(order => order.CheckoutId == primaryOrder.CheckoutId)
                    .ToListAsync(ct)
                : new List<eMarket.Domain.Sales.Orders.Order> { primaryOrder };

            var itemOrderId = Guid.TryParse(transaction.ItemId, out var parsedItemId)
                ? parsedItemId
                : Guid.Empty;

            var refundOrder = checkoutOrders.SingleOrDefault(order =>
                order.Id.Value == itemOrderId ||
                order.Items.Any(item => item.ProductId.Value == itemOrderId));

            if (refundOrder is null)
                return Results.Conflict(new { Error = "The iyzico item could not be mapped to one store order." });

            var refundOrderItemIds = refundOrder.Items
                .Select(item => item.ProductId.Value.ToString())
                .Append(refundOrder.Id.Value.ToString())
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            PaymentRefund? refund = null;
            PlatformRevenueLedgerEntry? originalRevenue = null;
            decimal remainingItemAmount = 0m;
            string? reservationError = null;
            var existingRefundFound = false;
            var idempotencyKey = parsedKey.ToString("N");

            await db.ExecuteInSerializableTransactionAsync(async token =>
            {
                var existing = await db.PaymentRefunds
                    .FirstOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, token);
                if (existing is not null)
                {
                    if (existing.PaymentId != payment.Id ||
                        existing.Amount != request.Amount ||
                        !string.Equals(existing.ProviderTransactionId,
                            request.ProviderTransactionId, StringComparison.Ordinal))
                    {
                        reservationError = "The idempotency key is already associated with a different refund.";
                        return;
                    }

                    refund = existing;
                    existingRefundFound = true;
                    return;
                }

                var activeRefunds = await db.PaymentRefunds
                    .Where(x => x.PaymentId == payment.Id &&
                        (x.Status == PaymentRefundStatus.Pending ||
                         x.Status == PaymentRefundStatus.Succeeded))
                    .ToListAsync(token);

                var itemReserved = activeRefunds
                    .Where(x => string.Equals(
                        x.ProviderTransactionId,
                        request.ProviderTransactionId,
                        StringComparison.Ordinal))
                    .Sum(x => x.Amount);

                remainingItemAmount = decimal.Round(
                    transaction.PaidPrice - itemReserved,
                    2,
                    MidpointRounding.AwayFromZero);
                if (request.Amount > remainingItemAmount)
                {
                    reservationError = "Refund amount exceeds this item's remaining iyzico refundable balance.";
                    return;
                }

                originalRevenue = await db.PlatformRevenueLedgerEntries
                    .FirstOrDefaultAsync(x =>
                        x.SourceType == "Payment" &&
                        x.SourceId == payment.Id.Value &&
                        x.BusinessId == refundOrder.BusinessId.Value &&
                        x.Kind == PlatformRevenueEntryKind.Recognition, token);
                var businessCommissionRateValue = await db.Businesses
                    .Where(x => x.Id == refundOrder.BusinessId)
                    .Select(x => (decimal?)x.PlatformCommissionRate)
                    .FirstOrDefaultAsync(token);

                if (!businessCommissionRateValue.HasValue)
                {
                    reservationError = "The store associated with this refund could not be found.";
                    return;
                }

                var businessCommissionRate = businessCommissionRateValue.Value;
                if (originalRevenue is null && businessCommissionRate > 0m)
                {
                    reservationError = "The original B2C revenue recognition entry is missing; reconcile the ledger before issuing a refund.";
                    return;
                }

                var priorReversals = originalRevenue is null
                    ? new List<PlatformRevenueLedgerEntry>()
                    : await db.PlatformRevenueLedgerEntries
                        .Where(x => x.OriginalEntryId == originalRevenue.Id &&
                            x.Kind == PlatformRevenueEntryKind.Reversal)
                        .ToListAsync(token);

                var reversedCommission = priorReversals.Sum(x => x.PlatformRevenueAmount);
                // PaymentRefund.ProviderTransactionId stores iyzico's
                // PaymentTransactionId, not the basket ItemId (product/order ID).
                // Resolve the transaction first so pending reversals are reserved
                // against the correct store's revenue recognition entry.
                var refundOrderTransactionIds = payment.GetProviderTransactions()
                    .Where(transaction => refundOrderItemIds.Contains(transaction.ItemId))
                    .Select(transaction => transaction.PaymentTransactionId)
                    .ToHashSet(StringComparer.Ordinal);

                var pendingCommission = activeRefunds
                    .Where(refundAttempt =>
                        refundAttempt.Status == PaymentRefundStatus.Pending &&
                        refundAttempt.ProviderTransactionId is not null &&
                        refundOrderTransactionIds.Contains(refundAttempt.ProviderTransactionId))
                    .Sum(refundAttempt => refundAttempt.PlatformCommissionReversalAmount);
                var remainingCommission = Math.Max(
                    0m,
                    (originalRevenue?.PlatformRevenueAmount ?? 0m) -
                    reversedCommission -
                    pendingCommission);
                var orderCommissionRate = originalRevenue is null || originalRevenue.GrossTransactionAmount <= 0m
                    ? businessCommissionRate
                    : originalRevenue.PlatformRevenueAmount / originalRevenue.GrossTransactionAmount * 100m;
                var commissionReversal = Math.Min(
                    remainingCommission,
                    decimal.Round(
                        request.Amount * orderCommissionRate / 100m,
                        2,
                        MidpointRounding.AwayFromZero));

                refund = PaymentRefund.CreatePending(
                    payment.Id.Value,
                    request.Amount,
                    commissionReversal,
                    payment.Amount.Currency.ToString(),
                    idempotencyKey,
                    DateTime.UtcNow,
                    request.ProviderTransactionId);
                db.PaymentRefunds.Add(refund);
                await db.SaveChangesAsync(token);
            }, ct);

            if (reservationError is not null)
                return Results.BadRequest(new { Error = reservationError, remainingItemAmount });
            if (refund is null)
                return Results.Problem(statusCode: StatusCodes.Status500InternalServerError,
                    title: "Refund reservation could not be created.");

            if (existingRefundFound && refund.Status == PaymentRefundStatus.Succeeded)
                return Results.Ok(new { refund.Id, Status = "Succeeded", refund.Amount, refund.Currency, refund.ProviderReference });
            if (existingRefundFound && refund.Status == PaymentRefundStatus.Pending)
                return Results.Accepted(value: new { refund.Id, Status = "PendingReconciliation", refund.Amount, refund.Currency });
            if (existingRefundFound && refund.Status == PaymentRefundStatus.Failed)
                return Results.Conflict(new { refund.Id, Status = "Failed", refund.ErrorCode });

            var ipAddress = httpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
            var providerResult = await gateway.RefundPaymentTransactionAsync(
                request.ProviderTransactionId,
                request.Amount,
                refund.Currency,
                idempotencyKey,
                ipAddress,
                ct);

            if (providerResult.IsUnknown)
            {
                return Results.Accepted(value: new
                {
                    refund.Id,
                    Status = "PendingReconciliation",
                    refund.Amount,
                    refund.Currency,
                    Message = "The provider result is unknown. This item refund remains reserved; reconcile before retrying."
                });
            }

            if (!providerResult.IsSuccess || string.IsNullOrWhiteSpace(providerResult.ProviderReference))
            {
                refund.MarkFailed("ProviderRefundFailed", DateTime.UtcNow);
                await db.SaveChangesAsync(ct);
                return Results.Problem(statusCode: StatusCodes.Status502BadGateway,
                    title: "iyzico item refund failed.", detail: providerResult.Error);
            }

            await db.ExecuteInSerializableTransactionAsync(async token =>
            {
                var trackedRefund = await db.PaymentRefunds
                    .FirstOrDefaultAsync(x => x.Id == refund.Id, token)
                    ?? throw new InvalidOperationException("Refund attempt no longer exists.");

                if (trackedRefund.Status == PaymentRefundStatus.Succeeded)
                    return;
                if (trackedRefund.Status != PaymentRefundStatus.Pending)
                    throw new InvalidOperationException("Refund attempt is no longer pending.");

                trackedRefund.MarkSucceeded(providerResult.ProviderReference!, DateTime.UtcNow);
                if (originalRevenue is not null && trackedRefund.PlatformCommissionReversalAmount > 0)
                {
                    db.PlatformRevenueLedgerEntries.Add(
                        PlatformRevenueLedgerEntry.Reverse(
                            originalRevenue,
                            trackedRefund.Amount,
                            trackedRefund.PlatformCommissionReversalAmount,
                            $"{trackedRefund.IdempotencyKey}:LEDGER",
                            providerResult.ProviderReference,
                            DateTime.UtcNow));
                }

                await db.SaveChangesAsync(token);
            }, ct);

            return Results.Ok(new
            {
                refund.Id,
                Status = "Succeeded",
                refund.Amount,
                refund.Currency,
                refund.ProviderReference,
                refund.ProviderTransactionId,
                PlatformCommissionReversed = refund.PlatformCommissionReversalAmount
            });
        })
        .RequireAuthorization()
        .WithName("RefundB2COrderPaymentItem")
        .WithTags("Admin Revenue");

        app.MapGet("/api/admin/b2c/refunds", async Task<IResult> (
            int? take,
            ICurrentUser currentUser,
            IBusinessDbContext db,
            CancellationToken ct) =>
        {
            if (!currentUser.IsAuthenticated || currentUser.UserId is null)
                return Results.Unauthorized();
            if (!currentUser.IsInRole(Roles.Admin) && !currentUser.IsInRole(Roles.SuperAdmin))
                return Results.Forbid();

            var pageSize = Math.Clamp(take ?? 50, 1, 200);
            var payments = await db.Payments.AsNoTracking()
                .Where(x => x.OrderId.HasValue &&
                    !x.PurchaseOrderId.HasValue &&
                    x.Status == PaymentStatus.Succeeded)
                .OrderByDescending(x => x.CreatedAt)
                .Take(pageSize)
                .ToListAsync(ct);
            var paymentIds = payments.Select(x => x.Id).ToArray();

            var refunds = paymentIds.Length == 0
                ? new List<PaymentRefund>()
                : await db.PaymentRefunds.AsNoTracking()
                    .Where(x => paymentIds.Contains(x.PaymentId))
                    .OrderByDescending(x => x.CreatedAtUtc)
                    .Take(pageSize * 4)
                    .ToListAsync(ct);

            var activeByTransaction = refunds
                .Where(x => x.Status == PaymentRefundStatus.Pending ||
                            x.Status == PaymentRefundStatus.Succeeded)
                .GroupBy(x => (x.PaymentId, x.ProviderTransactionId))
                .ToDictionary(x => x.Key, x => x.Sum(y => y.Amount));

            var refundableItems = payments.SelectMany(payment =>
                payment.GetProviderTransactions().Select(transaction =>
                {
                    var reserved = activeByTransaction.GetValueOrDefault(
                        (payment.Id, transaction.PaymentTransactionId), 0m);
                    return new
                    {
                        PaymentId = payment.Id.Value,
                        OrderId = payment.OrderId!.Value,
                        ItemId = transaction.ItemId,
                        ProviderTransactionId = transaction.PaymentTransactionId,
                        OriginalPaidAmount = transaction.PaidPrice,
                        ReservedOrRefundedAmount = reserved,
                        RefundableAmount = decimal.Round(
                            Math.Max(0m, transaction.PaidPrice - reserved),
                            2,
                            MidpointRounding.AwayFromZero),
                        Currency = payment.Amount.Currency.ToString(),
                        PaymentCreatedAtUtc = payment.CreatedAt
                    };
                }))
                .Where(x => x.RefundableAmount > 0)
                .ToList();

            var paymentById = payments.ToDictionary(x => x.Id);
            var refundHistory = refunds
                .Where(x => paymentById.ContainsKey(x.PaymentId))
                .Select(x => new
                {
                    RefundId = x.Id,
                    PaymentId = x.PaymentId.Value,
                    OrderId = paymentById[x.PaymentId].OrderId!.Value,
                    x.ProviderTransactionId,
                    x.Amount,
                    x.Currency,
                    Status = x.Status.ToString(),
                    x.ProviderReference,
                    x.ErrorCode,
                    x.PlatformCommissionReversalAmount,
                    x.CreatedAtUtc,
                    x.CompletedAtUtc
                })
                .ToList();

            return Results.Ok(new { RefundableItems = refundableItems, RefundHistory = refundHistory });
        })
        .RequireAuthorization()
        .WithName("GetB2CRefundManagement")
        .WithTags("Admin Revenue");

        return app;
    }
}

public sealed record CreateB2CPaymentRefundRequest(
    string ProviderTransactionId,
    decimal Amount,
    string IdempotencyKey);
