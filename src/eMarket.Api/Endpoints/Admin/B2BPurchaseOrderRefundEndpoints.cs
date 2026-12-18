using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Payments;
using eMarket.Domain.Revenue;
using eMarket.SharedKernel.Constants;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Admin;

public static class B2BPurchaseOrderRefundEndpoints
{
    public static IEndpointRouteBuilder MapB2BPurchaseOrderRefundEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/b2b/purchase-orders/{purchaseOrderId:guid}/refund", async Task<IResult> (
            Guid purchaseOrderId,
            CreateB2BPurchaseOrderRefundRequest request,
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
            if (purchaseOrderId == Guid.Empty || request.Amount <= 0 ||
                request.Amount != decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero) ||
                !Guid.TryParse(request.IdempotencyKey, out _))
                return Results.BadRequest(new { Error = "A positive refund amount with two-decimal precision and an idempotency key are required." });

            var order = await db.SupplierPurchaseOrders
                .FirstOrDefaultAsync(x => x.Id == purchaseOrderId, ct);
            if (order is null) return Results.NotFound();

            var payment = await db.Payments
                .Where(x => x.PurchaseOrderId == purchaseOrderId && x.Status == PaymentStatus.Succeeded)
                .OrderByDescending(x => x.UpdatedAt)
                .FirstOrDefaultAsync(ct);
            if (payment is null || string.IsNullOrWhiteSpace(payment.ProviderPaymentId) ||
                !order.PaymentConfirmedAtUtc.HasValue)
                return Results.Conflict(new { Error = "A provider-confirmed B2B payment is required before refund." });

            PaymentRefund? refund = null;
            PlatformRevenueLedgerEntry? originalRevenue = null;
            decimal commissionReversal = 0m;
            decimal remainingAmount = 0m;
            string? reservationError = null;
            var existingRefundFound = false;
            var idempotencyKey = Guid.Parse(request.IdempotencyKey).ToString("N");

            await db.ExecuteInSerializableTransactionAsync(async token =>
            {
                var existing = await db.PaymentRefunds
                    .FirstOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, token);
                if (existing is not null)
                {
                    if (existing.PaymentId != payment.Id || existing.Amount != request.Amount)
                    {
                        reservationError = "The idempotency key is already associated with a different payment or amount.";
                        return;
                    }

                    refund = existing;
                    existingRefundFound = true;
                    return;
                }

                var activeRefunds = await db.PaymentRefunds
                    .Where(x => x.PaymentId == payment.Id &&
                        (x.Status == PaymentRefundStatus.Pending || x.Status == PaymentRefundStatus.Succeeded))
                    .ToListAsync(token);

                remainingAmount = decimal.Round(
                    payment.Amount.Amount - activeRefunds.Sum(x => x.Amount),
                    2,
                    MidpointRounding.AwayFromZero);
                if (request.Amount > remainingAmount)
                {
                    reservationError = "Refund amount exceeds the remaining refundable balance.";
                    return;
                }

                originalRevenue = await db.PlatformRevenueLedgerEntries
                    .FirstOrDefaultAsync(x =>
                        x.SourceType == "SupplierPurchaseOrder" &&
                        x.SourceId == purchaseOrderId &&
                        x.Kind == PlatformRevenueEntryKind.Recognition, token);

                if (order.CommissionRateSnapshot > 0 && originalRevenue is null)
                {
                    reservationError = "The B2B revenue recognition entry is missing; reconcile the ledger before issuing a refund.";
                    return;
                }

                var priorReversals = originalRevenue is null
                    ? new List<PlatformRevenueLedgerEntry>()
                    : await db.PlatformRevenueLedgerEntries
                        .Where(x => x.OriginalEntryId == originalRevenue.Id &&
                            x.Kind == PlatformRevenueEntryKind.Reversal)
                        .ToListAsync(token);

                if (originalRevenue is not null)
                {
                    var reversedGross = priorReversals.Sum(x => x.GrossTransactionAmount);
                    var pendingGrossReserved = activeRefunds
                        .Where(x => x.Status == PaymentRefundStatus.Pending)
                        .Sum(x => x.Amount);
                    var remainingRecognizedGross = decimal.Round(
                        originalRevenue.GrossTransactionAmount - reversedGross -
                        pendingGrossReserved, 2, MidpointRounding.AwayFromZero);
                    if (request.Amount > remainingRecognizedGross)
                    {
                        reservationError = "Refund exceeds the remaining recognized transaction value.";
                        return;
                    }

                    var reversedCommission = priorReversals.Sum(x => x.PlatformRevenueAmount);
                    var reservedPendingCommission = activeRefunds
                        .Where(x => x.Status == PaymentRefundStatus.Pending)
                        .Sum(x => x.PlatformCommissionReversalAmount);
                    var remainingCommission = decimal.Round(
                        originalRevenue.PlatformRevenueAmount - reversedCommission - reservedPendingCommission,
                        2,
                        MidpointRounding.AwayFromZero);
                    commissionReversal = Math.Min(
                        Math.Max(0m, remainingCommission),
                        decimal.Round(request.Amount * order.CommissionRateSnapshot / 100m,
                            2, MidpointRounding.AwayFromZero));
                }

                refund = PaymentRefund.CreatePending(
                    payment.Id.Value,
                    request.Amount,
                    commissionReversal,
                    payment.Amount.Currency.ToString(),
                    idempotencyKey,
                    DateTime.UtcNow);
                db.PaymentRefunds.Add(refund);
                await db.SaveChangesAsync(token);
            }, ct);

            if (reservationError is not null)
                return Results.BadRequest(new { Error = reservationError, remainingAmount });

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
            var providerResult = await gateway.RefundPaymentAsync(
                payment.ProviderPaymentId,
                request.Amount,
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
                    Message = "The provider result is unknown. This idempotency key is reserved; reconcile it before retrying."
                });
            }

            if (!providerResult.IsSuccess || string.IsNullOrWhiteSpace(providerResult.ProviderReference))
            {
                refund.MarkFailed("ProviderRefundFailed", DateTime.UtcNow);
                await db.SaveChangesAsync(ct);
                return Results.Problem(statusCode: StatusCodes.Status502BadGateway, title: "iyzico refund failed.", detail: providerResult.Error);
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
                PlatformCommissionReversed = refund.PlatformCommissionReversalAmount
            });
        })
        .RequireAuthorization()
        .WithName("RefundB2BSupplierPurchaseOrder")
        .WithTags("Admin Revenue");

        return app;
    }
}

public sealed record CreateB2BPurchaseOrderRefundRequest(decimal Amount, string IdempotencyKey);
