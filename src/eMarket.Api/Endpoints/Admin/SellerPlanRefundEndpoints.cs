using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Revenue;
using eMarket.SharedKernel.Constants;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Admin;

public static class SellerPlanRefundEndpoints
{
    public static IEndpointRouteBuilder MapSellerPlanRefundEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/seller-plan-management")
            .RequireAuthorization(policy => policy.RequireRole(Roles.SuperAdmin));

        group.MapPost("/payments/{paymentId:guid}/refund", async Task<IResult> (
            Guid paymentId,
            CreateSellerPlanRefundRequest request,
            HttpContext httpContext,
            IBusinessDbContext db,
            IPaymentGateway gateway,
            CancellationToken ct) =>
        {
            if (paymentId == Guid.Empty ||
                !Guid.TryParse(request.IdempotencyKey, out var parsedKey))
                return Results.BadRequest(new { Error = "A valid payment ID and GUID idempotency key are required." });

            var payment = await db.SellerPlanPayments
                .FirstOrDefaultAsync(x => x.Id == paymentId, ct);
            if (payment is null)
                return Results.NotFound();
            if (payment.Status != "Paid" || string.IsNullOrWhiteSpace(payment.ProviderPaymentId))
                return Results.Conflict(new { Error = "Only provider-confirmed paid Seller Pro transactions can be refunded." });

            SellerPlanRefund? refund = null;
            PlatformRevenueLedgerEntry? originalRevenue = null;
            string? reservationError = null;
            var existingRefundFound = false;
            var idempotencyKey = parsedKey.ToString("N");

            await db.ExecuteInSerializableTransactionAsync(async token =>
            {
                var existing = await db.SellerPlanRefunds
                    .FirstOrDefaultAsync(x => x.IdempotencyKey == idempotencyKey, token);
                if (existing is not null)
                {
                    if (existing.SellerPlanPaymentId != paymentId ||
                        existing.Amount != payment.Amount)
                    {
                        reservationError = "The idempotency key is already associated with a different Seller Pro refund.";
                        return;
                    }

                    refund = existing;
                    existingRefundFound = true;
                    return;
                }

                var activeRefund = await db.SellerPlanRefunds
                    .AnyAsync(x => x.SellerPlanPaymentId == paymentId &&
                        (x.Status == SellerPlanRefundStatus.Pending ||
                         x.Status == SellerPlanRefundStatus.Succeeded), token);
                if (activeRefund)
                {
                    reservationError = "A full refund is already pending or completed for this Seller Pro payment.";
                    return;
                }

                originalRevenue = await db.PlatformRevenueLedgerEntries
                    .FirstOrDefaultAsync(x =>
                        x.SourceType == "SellerPlanPayment" &&
                        x.SourceId == paymentId &&
                        x.Kind == PlatformRevenueEntryKind.Recognition, token);
                if (originalRevenue is null ||
                    originalRevenue.PlatformRevenueAmount != payment.Amount ||
                    originalRevenue.GrossTransactionAmount != payment.Amount)
                {
                    reservationError = "The original Seller Pro revenue entry is missing or does not match the payment amount.";
                    return;
                }

                refund = SellerPlanRefund.CreatePending(
                    paymentId,
                    payment.Amount,
                    payment.Currency,
                    idempotencyKey,
                    DateTime.UtcNow);
                db.SellerPlanRefunds.Add(refund);
                await db.SaveChangesAsync(token);
            }, ct);

            if (reservationError is not null)
                return Results.Conflict(new { Error = reservationError });
            if (refund is null)
                return Results.Problem(statusCode: StatusCodes.Status500InternalServerError,
                    title: "Seller Pro refund reservation could not be created.");

            if (existingRefundFound && refund.Status == SellerPlanRefundStatus.Succeeded)
                return Results.Ok(new { refund.Id, Status = "Succeeded", refund.Amount, refund.Currency, refund.ProviderReference });
            if (existingRefundFound && refund.Status == SellerPlanRefundStatus.Pending)
                return Results.Accepted(value: new { refund.Id, Status = "PendingReconciliation", refund.Amount, refund.Currency });
            if (existingRefundFound && refund.Status == SellerPlanRefundStatus.Failed)
                return Results.Conflict(new { refund.Id, Status = "Failed", refund.ErrorCode });

            var ipAddress = httpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
            var providerResult = await gateway.RefundPaymentAsync(
                payment.ProviderPaymentId,
                refund.Amount,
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
                    Message = "The provider result is unknown. This full refund remains reserved; reconcile before retrying."
                });
            }

            if (!providerResult.IsSuccess || string.IsNullOrWhiteSpace(providerResult.ProviderReference))
            {
                refund.MarkFailed("ProviderRefundFailed", DateTime.UtcNow);
                await db.SaveChangesAsync(ct);
                return Results.Problem(statusCode: StatusCodes.Status502BadGateway,
                    title: "iyzico Seller Pro refund failed.", detail: providerResult.Error);
            }

            await db.ExecuteInSerializableTransactionAsync(async token =>
            {
                var trackedRefund = await db.SellerPlanRefunds
                    .FirstOrDefaultAsync(x => x.Id == refund.Id, token)
                    ?? throw new InvalidOperationException("Seller Pro refund attempt no longer exists.");
                if (trackedRefund.Status == SellerPlanRefundStatus.Succeeded)
                    return;
                if (trackedRefund.Status != SellerPlanRefundStatus.Pending)
                    throw new InvalidOperationException("Seller Pro refund is no longer pending.");

                var trackedPayment = await db.SellerPlanPayments
                    .FirstOrDefaultAsync(x => x.Id == paymentId, token)
                    ?? throw new InvalidOperationException("Seller Pro payment no longer exists.");
                var subscription = await db.SellerPlanSubscriptions
                    .FirstOrDefaultAsync(x => x.Id == trackedPayment.SellerPlanSubscriptionId, token)
                    ?? throw new InvalidOperationException("Seller Pro subscription no longer exists.");

                trackedRefund.MarkSucceeded(providerResult.ProviderReference!, DateTime.UtcNow);
                trackedPayment.MarkAsRefunded();
                subscription.MarkAsRefunded(DateTime.UtcNow);

                db.PlatformRevenueLedgerEntries.Add(
                    PlatformRevenueLedgerEntry.Reverse(
                        originalRevenue!,
                        trackedRefund.Amount,
                        trackedRefund.Amount,
                        $"{trackedRefund.IdempotencyKey}:LEDGER",
                        providerResult.ProviderReference,
                        DateTime.UtcNow));

                await db.SaveChangesAsync(token);
            }, ct);

            return Results.Ok(new
            {
                refund.Id,
                Status = "Succeeded",
                refund.Amount,
                refund.Currency,
                refund.ProviderReference,
                SubscriptionStatus = "Refunded"
            });
        })
        .WithName("RefundSellerProPayment")
        .WithTags("Admin Revenue");

        group.MapGet("/refunds", async (
            IBusinessDbContext db,
            CancellationToken ct) =>
        {
            var refunds = await (
                from refund in db.SellerPlanRefunds.AsNoTracking()
                join payment in db.SellerPlanPayments.AsNoTracking()
                    on refund.SellerPlanPaymentId equals payment.Id
                join business in db.Businesses.AsNoTracking()
                    on payment.BusinessId equals business.Id
                orderby refund.CreatedAtUtc descending
                select new
                {
                    refund.Id,
                    refund.SellerPlanPaymentId,
                    BusinessId = payment.BusinessId.Value,
                    BusinessName = business.Name.Value,
                    refund.Amount,
                    refund.Currency,
                    Status = refund.Status.ToString(),
                    refund.ProviderReference,
                    refund.ErrorCode,
                    refund.CreatedAtUtc,
                    refund.CompletedAtUtc
                })
                .Take(200)
                .ToListAsync(ct);

            return Results.Ok(refunds);
        })
        .WithName("GetSellerProRefunds")
        .WithTags("Admin Revenue");

        return app;
    }
}

public sealed record CreateSellerPlanRefundRequest(string IdempotencyKey);
