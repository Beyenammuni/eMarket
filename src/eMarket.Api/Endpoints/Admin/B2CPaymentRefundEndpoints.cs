using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Payments;
using eMarket.SharedKernel.Constants;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Admin;

public static class B2CPaymentRefundEndpoints
{
    public static async Task<IResult> RefundAsync(
        Guid paymentId,
        CreateB2CPaymentRefundRequest request,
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

        return await AdminPaymentRefund.ExecuteAsync(db, gateway, paymentId, request.ProviderTransactionId,
            request.Amount, parsedKey.ToString("N"), httpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1", ct);
    }

    public static IEndpointRouteBuilder MapB2CPaymentRefundEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/admin/b2c/payments/{paymentId:guid}/refunds", RefundAsync)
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
