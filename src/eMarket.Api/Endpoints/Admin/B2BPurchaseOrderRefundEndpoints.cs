using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Payments;
using eMarket.Domain.Procurement;
using eMarket.Domain.Revenue;
using eMarket.SharedKernel.Constants;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Admin;

public static class B2BPurchaseOrderRefundEndpoints
{
    public static IEndpointRouteBuilder MapB2BPurchaseOrderRefundEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/b2b/purchase-orders/{purchaseOrderId:guid}/refund", async (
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
                string.IsNullOrWhiteSpace(request.IdempotencyKey) ||
                request.IdempotencyKey.Trim().Length > 120)
                return Results.BadRequest(new { Error = "A positive refund amount and idempotency key are required." });

            var existing = await db.PaymentRefunds.AsNoTracking()
                .FirstOrDefaultAsync(x => x.IdempotencyKey == request.IdempotencyKey.Trim(), ct);
            if (existing is not null)
            {
                return existing.Status switch
                {
                    PaymentRefundStatus.Succeeded => Results.Ok(new { existing.Id, Status = "Succeeded", existing.Amount, existing.Currency, existing.ProviderReference }),
                    PaymentRefundStatus.Pending => Results.Accepted(value: new { existing.Id, Status = "Pending", existing.Amount, existing.Currency }),
                    _ => Results.Conflict(new { existing.Id, Status = "Failed", existing.ErrorCode })
                };
            }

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

            var previousRefunds = await db.PaymentRefunds
                .Where(x => x.PaymentId == payment.Id.Value &&
                    (x.Status == PaymentRefundStatus.Pending || x.Status == PaymentRefundStatus.Succeeded))
                .ToListAsync(ct);
            var reservedAmount = previousRefunds.Sum(x => x.Amount);
            var remainingAmount = decimal.Round(payment.Amount.Amount - reservedAmount, 2, MidpointRounding.AwayFromZero);
            if (request.Amount > remainingAmount)
                return Results.BadRequest(new { Error = "Refund amount exceeds the remaining refundable balance.", remainingAmount });

            var originalRevenue = await db.PlatformRevenueLedgerEntries
                .FirstOrDefaultAsync(x =>
                    x.SourceType == "SupplierPurchaseOrder" &&
                    x.SourceId == purchaseOrderId &&
                    x.Kind == PlatformRevenueEntryKind.Recognition, ct);

            if (order.CommissionRateSnapshot > 0 && originalRevenue is null)
                return Results.Conflict(new { Error = "The B2B revenue recognition entry is missing; reconcile the ledger before issuing a refund." });

            List<PlatformRevenueLedgerEntry> priorReversals = originalRevenue is null
                ? new List<PlatformRevenueLedgerEntry>()
                : await db.PlatformRevenueLedgerEntries
                    .Where(x => x.OriginalEntryId == originalRevenue.Id &&
                        x.Kind == PlatformRevenueEntryKind.Reversal)
                    .ToListAsync(ct);

            var priorReversedGross = priorReversals.Sum(x => x.GrossTransactionAmount);
            var priorReversedRevenue = priorReversals.Sum(x => x.PlatformRevenueAmount);
            var remainingRecognizedGross = originalRevenue is null
                ? 0m
                : decimal.Round(originalRevenue.GrossTransactionAmount - priorReversedGross, 2);
            var remainingRecognizedRevenue = originalRevenue is null
                ? 0m
                : decimal.Round(originalRevenue.PlatformRevenueAmount - priorReversedRevenue, 2);

            if (originalRevenue is not null && request.Amount > remainingRecognizedGross)
                return Results.BadRequest(new { Error = "Refund exceeds the remaining recognized transaction value." });

            var commissionReversal = originalRevenue is null
                ? 0m
                : Math.Min(
                    remainingRecognizedRevenue,
                    decimal.Round(request.Amount * order.CommissionRateSnapshot / 100m, 2, MidpointRounding.AwayFromZero));

            var refund = PaymentRefund.CreatePending(
                payment.Id.Value,
                request.Amount,
                payment.Amount.Currency.ToString(),
                request.IdempotencyKey.Trim(),
                DateTime.UtcNow);
            db.PaymentRefunds.Add(refund);
            await db.SaveChangesAsync(ct);

            var ipAddress = httpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
            var providerResult = await gateway.RefundPaymentAsync(
                payment.ProviderPaymentId,
                request.Amount,
                request.IdempotencyKey.Trim(),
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
                return Results.BadGateway(new { refund.Id, Status = "Failed", Error = providerResult.Error });
            }

            await db.ExecuteInSerializableTransactionAsync(async token =>
            {
                var trackedRefund = await db.PaymentRefunds
                    .FirstOrDefaultAsync(x => x.Id == refund.Id, token)
                    ?? throw new InvalidOperationException("Refund attempt no longer exists.");

                if (trackedRefund.Status == PaymentRefundStatus.Succeeded)
                    return;
                trackedRefund.MarkSucceeded(providerResult.ProviderReference!, DateTime.UtcNow);

                if (originalRevenue is not null && commissionReversal > 0)
                {
                    db.PlatformRevenueLedgerEntries.Add(
                        PlatformRevenueLedgerEntry.Reverse(
                            originalRevenue,
                            request.Amount,
                            commissionReversal,
                            $"{request.IdempotencyKey.Trim()}:LEDGER",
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
                PlatformCommissionReversed = commissionReversal
            });
        })
        .RequireAuthorization()
        .WithName("RefundB2BSupplierPurchaseOrder")
        .WithTags("Admin Revenue");

        return app;
    }
}

public sealed record CreateB2BPurchaseOrderRefundRequest(decimal Amount, string IdempotencyKey);
