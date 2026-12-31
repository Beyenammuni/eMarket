using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Payments;
using eMarket.SharedKernel.Constants;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Admin;

public static class B2BPurchaseOrderRefundEndpoints
{
    public static async Task<IResult> RefundAsync(
        Guid purchaseOrderId,
        CreateB2BPurchaseOrderRefundRequest request,
        HttpContext httpContext,
        ICurrentUser currentUser,
        IBusinessDbContext db,
        IPaymentGateway gateway,
        CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
            return Results.Unauthorized();
        if (!currentUser.IsInRole(Roles.Admin) && !currentUser.IsInRole(Roles.SuperAdmin))
            return Results.Forbid();
        if (purchaseOrderId == Guid.Empty || request.Amount <= 0 ||
            request.Amount != decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero) ||
            !Guid.TryParse(request.IdempotencyKey, out var parsedKey))
            return Results.BadRequest(new { Error = "A positive refund amount with two-decimal precision and an idempotency key are required." });

        return await AdminPaymentRefund.ExecuteAsync(db, gateway, purchaseOrderId, null,
            request.Amount, parsedKey.ToString("N"), httpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1", ct);
    }

    public static IEndpointRouteBuilder MapB2BPurchaseOrderRefundEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/b2b/purchase-orders/{purchaseOrderId:guid}/refund", RefundAsync)
        .RequireAuthorization()
        .WithName("RefundB2BSupplierPurchaseOrder")
        .WithTags("Admin Revenue");

        app.MapGet("/api/admin/b2b/refunds", async Task<IResult> (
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
            var payments = await db.Payments
                .AsNoTracking()
                .Where(x => x.PurchaseOrderId.HasValue && x.Status == PaymentStatus.Succeeded)
                .OrderByDescending(x => x.CreatedAt)
                .Take(pageSize)
                .ToListAsync(ct);

            var paymentIds = payments.Select(x => x.Id).ToArray();
            var reservedByPayment = paymentIds.Length == 0
                ? new Dictionary<PaymentId, decimal>()
                : await db.PaymentRefunds
                    .AsNoTracking()
                    .Where(x => paymentIds.Contains(x.PaymentId) &&
                        (x.Status == PaymentRefundStatus.Pending || x.Status == PaymentRefundStatus.Succeeded))
                    .GroupBy(x => x.PaymentId)
                    .Select(group => new { PaymentId = group.Key, Amount = group.Sum(x => x.Amount) })
                    .ToDictionaryAsync(x => x.PaymentId, x => x.Amount, ct);

            // Keep the history response bounded without truncating the balance calculation.
            var refunds = paymentIds.Length == 0
                ? new List<PaymentRefund>()
                : await db.PaymentRefunds
                    .AsNoTracking()
                    .Where(x => paymentIds.Contains(x.PaymentId))
                    .OrderByDescending(x => x.CreatedAtUtc)
                    .Take(pageSize)
                    .ToListAsync(ct);

            var paymentById = payments.ToDictionary(x => x.Id);

            var refundablePayments = payments
                .Select(payment =>
                {
                    var reserved = reservedByPayment.GetValueOrDefault(payment.Id, 0m);
                    var refundable = decimal.Round(
                        Math.Max(0m, payment.Amount.Amount - reserved),
                        2,
                        MidpointRounding.AwayFromZero);

                    return new
                    {
                        PaymentId = payment.Id.Value,
                        PurchaseOrderId = payment.PurchaseOrderId!.Value,
                        OriginalAmount = payment.Amount.Amount,
                        Currency = payment.Amount.Currency.ToString(),
                        ReservedOrRefundedAmount = reserved,
                        RefundableAmount = refundable,
                        PaymentCreatedAtUtc = payment.CreatedAt
                    };
                })
                .Where(x => x.RefundableAmount > 0)
                .ToList();

            var refundHistory = refunds
                .Where(refund => paymentById.ContainsKey(refund.PaymentId))
                .Select(refund =>
                {
                    var payment = paymentById[refund.PaymentId];
                    return new
                    {
                        RefundId = refund.Id,
                        PaymentId = refund.PaymentId.Value,
                        PurchaseOrderId = payment.PurchaseOrderId!.Value,
                        refund.Amount,
                        refund.Currency,
                        Status = refund.Status.ToString(),
                        refund.ProviderReference,
                        refund.ErrorCode,
                        refund.PlatformCommissionReversalAmount,
                        refund.CreatedAtUtc,
                        refund.CompletedAtUtc
                    };
                })
                .ToList();

            return Results.Ok(new { RefundablePayments = refundablePayments, RefundHistory = refundHistory });
        })
        .RequireAuthorization()
        .WithName("GetB2BRefundManagement")
        .WithTags("Admin Revenue");

        return app;
    }
}

public sealed record CreateB2BPurchaseOrderRefundRequest(decimal Amount, string IdempotencyKey);
