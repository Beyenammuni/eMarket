using eMarket.Application.Common.Interfaces;
using eMarket.Application.Sales.Payments.Services;
using eMarket.Domain.Payments;
using eMarket.Domain.Revenue;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Admin;

internal static class AdminPaymentRefund
{
    internal static async Task<IResult> ExecuteAsync(IBusinessDbContext db, IPaymentGateway gateway,
        Guid reference, string? transaction, decimal amount, string key, string ipAddress, CancellationToken ct)
    {
        var result = await RefundReservation.ReserveAsync(db, reference, transaction, amount, key, ct);
        if (result.IsFailure)
            return result.Error.Code switch
            {
                "Refund.NotFound" => Results.NotFound(),
                "Refund.ExceedsBalance" => Results.BadRequest(new { Error = result.Error.Description }),
                "Refund.KeyConflict" => Results.Conflict(new { Error = result.Error.Description }),
                _ => Results.Conflict(new { Status = "PendingReconciliation", Error = result.Error.Description })
            };

        var reservation = result.Value!;
        var refund = reservation.Refund;
        if (reservation.Replay)
        {
            return refund.Status switch
            {
                PaymentRefundStatus.Succeeded => Results.Ok(new { refund.Id, Status = "Succeeded",
                    refund.Amount, refund.Currency, refund.ProviderReference }),
                PaymentRefundStatus.Pending => Results.Accepted(value: new { refund.Id,
                    Status = "PendingReconciliation", refund.Amount, refund.Currency }),
                _ => Results.Conflict(new { refund.Id, Status = "Failed", refund.ErrorCode })
            };
        }

        var provider = transaction is null
            ? await gateway.RefundPaymentAsync(reservation.Payment.ProviderPaymentId!, refund.Amount,
                refund.IdempotencyKey, ipAddress, ct)
            : await gateway.RefundPaymentTransactionAsync(transaction, refund.Amount, refund.Currency,
                refund.IdempotencyKey, ipAddress, ct);

        if (provider.IsUnknown || (provider.IsSuccess && string.IsNullOrWhiteSpace(provider.ProviderReference)))
            return Results.Accepted(value: new { refund.Id, Status = "PendingReconciliation",
                refund.Amount, refund.Currency, Message = "Provider outcome unresolved; reconcile before retrying." });

        await db.ExecuteInSerializableTransactionAsync(async token =>
        {
            // Query the persisted state, not the entity cached when the reservation was created.
            var status = await db.PaymentRefunds.AsNoTracking().Where(x => x.Id == refund.Id)
                .Select(x => x.Status).SingleAsync(token);
            if (status == PaymentRefundStatus.Succeeded && provider.IsSuccess) return;
            if (status != PaymentRefundStatus.Pending)
                throw new InvalidOperationException("Refund attempt is no longer pending.");

            if (!provider.IsSuccess)
                refund.MarkFailed("ProviderRefundFailed", DateTime.UtcNow);
            else
            {
                refund.MarkSucceeded(provider.ProviderReference!, DateTime.UtcNow);
                if (refund.PlatformCommissionReversalAmount > 0m)
                    db.PlatformRevenueLedgerEntries.Add(PlatformRevenueLedgerEntry.Reverse(
                        reservation.Recognition!, refund.Amount, refund.PlatformCommissionReversalAmount,
                        $"{refund.IdempotencyKey}:LEDGER", provider.ProviderReference, DateTime.UtcNow, refund.Id));
            }
            await db.SaveChangesAsync(token);
        }, ct);

        if (!provider.IsSuccess)
            return Results.Problem(statusCode: StatusCodes.Status502BadGateway,
                title: "iyzico refund failed.", detail: provider.Error);
        return Results.Ok(new
        {
            refund.Id, Status = "Succeeded", refund.Amount, refund.Currency, refund.ProviderReference,
            refund.ProviderTransactionId, PlatformCommissionReversed = refund.PlatformCommissionReversalAmount
        });
    }
}
