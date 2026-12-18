using System.Security.Cryptography;
using System.Text;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Reports.SettlementReconciliation;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Payments;
using eMarket.Domain.Revenue;
using eMarket.SharedKernel.Constants;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Admin;

public static class IyzicoSettlementReconciliationEndpoints
{
    private const long MaxFileSizeBytes = 10 * 1024 * 1024;

    public static IEndpointRouteBuilder MapIyzicoSettlementReconciliationEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/revenue/settlements")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin, Roles.SuperAdmin))
            .WithTags("Admin Revenue Reconciliation");

        group.MapPost("/iyzico/import", async Task<IResult> (
            IFormFile file,
            ICurrentUser currentUser,
            IBusinessDbContext db,
            CancellationToken ct) =>
        {
            if (file is null || file.Length == 0 || file.Length > MaxFileSizeBytes)
                return Results.BadRequest(new { Error = "Upload a non-empty iyzico CSV file up to 10 MB." });

            var safeFileName = Path.GetFileName(file.FileName);
            if (!safeFileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                return Results.BadRequest(new { Error = "Only CSV settlement reports are accepted." });

            await using var stream = new MemoryStream();
            await file.CopyToAsync(stream, ct);
            var bytes = stream.ToArray();
            var hash = Convert.ToHexString(SHA256.HashData(bytes));
            var csv = Encoding.UTF8.GetString(bytes);

            IyzicoSettlementCsvParseResult parsed;
            try
            {
                parsed = IyzicoSettlementCsvParser.Parse(csv);
            }
            catch (FormatException ex)
            {
                return Results.BadRequest(new { Error = ex.Message });
            }

            if (parsed.Rows.Count > 20_000)
                return Results.BadRequest(new { Error = "A settlement report cannot contain more than 20,000 transaction rows." });

            var existingBatch = await db.IyzicoSettlementBatches
                .AsNoTracking()
                .FirstOrDefaultAsync(x => x.FileSha256 == hash, ct);
            if (existingBatch is not null)
                return Results.Ok(new { Duplicate = true, Batch = ToBatchSummary(existingBatch) });

            var summary = parsed.Summary;
            var currency = summary?.Currency ?? parsed.Rows[0].Currency;
            var importedAt = DateTime.UtcNow;
            var batch = IyzicoSettlementBatch.Create(
                safeFileName,
                hash,
                currency,
                summary?.NetAmount,
                summary?.TotalMerchantPayoutAmount,
                summary?.SettlementReferenceCode ?? parsed.Rows.Select(x => x.SettlementReferenceCode).FirstOrDefault(x => !string.IsNullOrWhiteSpace(x)),
                summary?.BankReferenceCode,
                summary?.BankName,
                summary?.SettlementDateUtc ?? parsed.Rows.Select(x => x.SettlementDateUtc).FirstOrDefault(x => x.HasValue),
                currentUser.UserId!.Value,
                importedAt);

            var lines = new List<IyzicoSettlementLine>(parsed.Rows.Count);
            var matched = 0;
            var unmatched = 0;
            var discrepancies = 0;

            foreach (var row in parsed.Rows)
            {
                var match = await MatchRowAsync(row, db, ct);
                var line = IyzicoSettlementLine.Create(
                    batch.Id,
                    row.RowNumber,
                    row.TransactionDateUtc,
                    row.TransactionType,
                    row.TransactionStatus,
                    row.PaymentTransactionId,
                    row.ProviderPaymentId,
                    row.ConversationId,
                    row.Currency,
                    row.Price,
                    row.PaidPrice,
                    row.IyzicoCommissionFee,
                    row.SettlementAmount,
                    row.SubMerchantPayout,
                    row.SettlementReferenceCode,
                    row.SettlementDateUtc,
                    match.Status,
                    match.PaymentId,
                    match.SellerPlanPaymentId,
                    match.RefundId,
                    match.ExpectedAmount,
                    match.Note);

                lines.Add(line);
                switch (match.Status)
                {
                    case "Matched":
                        matched++;
                        break;
                    case "Discrepancy":
                        discrepancies++;
                        break;
                    default:
                        unmatched++;
                        break;
                }
            }

            batch.SetReconciliationCounts(lines.Count, matched, unmatched, discrepancies);

            try
            {
                await db.ExecuteInSerializableTransactionAsync(async token =>
                {
                    var duplicate = await db.IyzicoSettlementBatches
                        .AnyAsync(x => x.FileSha256 == hash, token);
                    if (duplicate)
                        throw new InvalidOperationException("This settlement file was imported concurrently.");

                    db.IyzicoSettlementBatches.Add(batch);
                    db.IyzicoSettlementLines.AddRange(lines);
                    await db.SaveChangesAsync(token);
                }, ct);
            }
            catch (InvalidOperationException ex) when (
                ex.Message.Contains("imported concurrently", StringComparison.OrdinalIgnoreCase))
            {
                var duplicate = await db.IyzicoSettlementBatches.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.FileSha256 == hash, ct);
                if (duplicate is not null)
                    return Results.Ok(new { Duplicate = true, Batch = ToBatchSummary(duplicate) });
                throw;
            }

            return Results.Created(
                $"/api/admin/revenue/settlements/{batch.Id}",
                new { Duplicate = false, Batch = ToBatchSummary(batch) });
        })
        .DisableAntiforgery()
        .WithName("ImportIyzicoSettlementReport");

        group.MapGet("/", async (
            int? take,
            IBusinessDbContext db,
            CancellationToken ct) =>
        {
            var pageSize = Math.Clamp(take ?? 50, 1, 200);
            var batches = await db.IyzicoSettlementBatches.AsNoTracking()
                .OrderByDescending(x => x.ImportedAtUtc)
                .Take(pageSize)
                .ToListAsync(ct);
            return Results.Ok(batches.Select(ToBatchSummary));
        })
        .WithName("GetIyzicoSettlementBatches");

        group.MapGet("/{batchId:guid}", async (
            Guid batchId,
            IBusinessDbContext db,
            CancellationToken ct) =>
        {
            var batch = await db.IyzicoSettlementBatches.AsNoTracking()
                .FirstOrDefaultAsync(x => x.Id == batchId, ct);
            if (batch is null)
                return Results.NotFound();

            var lines = await db.IyzicoSettlementLines.AsNoTracking()
                .Where(x => x.BatchId == batchId)
                .OrderBy(x => x.RowNumber)
                .ToListAsync(ct);

            return Results.Ok(new { Batch = ToBatchSummary(batch), Lines = lines });
        })
        .WithName("GetIyzicoSettlementBatch");

        group.MapPost("/{batchId:guid}/bank-match", async Task<IResult> (
            Guid batchId,
            ConfirmBankSettlementMatchRequest request,
            IBusinessDbContext db,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.BankReferenceCode) ||
                request.Amount < 0 ||
                string.IsNullOrWhiteSpace(request.Currency) ||
                request.Currency.Trim().Length != 3 ||
                request.StatementDateUtc.Kind != DateTimeKind.Utc)
                return Results.BadRequest(new { Error = "A bank reference, non-negative amount, three-letter currency and UTC statement date are required." });

            var batch = await db.IyzicoSettlementBatches
                .FirstOrDefaultAsync(x => x.Id == batchId, ct);
            if (batch is null)
                return Results.NotFound();

            try
            {
                batch.RecordBankStatementMatch(
                    request.BankReferenceCode,
                    request.Amount,
                    request.Currency,
                    request.StatementDateUtc);
            }
            catch (InvalidOperationException ex)
            {
                return Results.Conflict(new { Error = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { Error = ex.Message });
            }

            await db.SaveChangesAsync(ct);
            return Results.Ok(ToBatchSummary(batch));
        })
        .WithName("ConfirmBankSettlementMatch");

        return app;
    }

    private static async Task<SettlementMatchResult> MatchRowAsync(
        IyzicoSettlementCsvRow row,
        IBusinessDbContext db,
        CancellationToken ct)
    {
        var type = row.TransactionType.Trim().ToUpperInvariant();
        if (type is "AUTH" or "PREAUTH" or "CANCEL" or "CANCELLATION" or "CHARGE" or "DISPUTE")
            return new("ReviewRequired", null, null, null, null,
                "Authorization, cancellation, charge and dispute rows require a separate financial workflow.");

        if (type is not ("POSTAUTH" or "PAYMENT" or "REFUND" or "REFUND_PAYMENT"))
            return new("ReviewRequired", null, null, null, null,
                "The iyzico transaction type is not supported by the current reconciliation rules.");

        if (type is "REFUND" or "REFUND_PAYMENT")
        {
            var refundKey = NormalizeIdempotencyKey(row.RefundConversationId);
            if (!string.IsNullOrWhiteSpace(refundKey))
            {
                var paymentRefund = await db.PaymentRefunds.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.IdempotencyKey == refundKey, ct);
                if (paymentRefund is not null)
                {
                    var amount = row.Price ?? row.PaidPrice;
                    var refundPayment = await db.Payments.AsNoTracking()
                        .FirstOrDefaultAsync(x => x.Id == paymentRefund.PaymentId, ct);
                    var providerPaymentMatches = string.IsNullOrWhiteSpace(row.ProviderPaymentId) ||
                        (refundPayment is not null && string.Equals(
                            row.ProviderPaymentId, refundPayment.ProviderPaymentId, StringComparison.Ordinal));
                    var transactionMatches = paymentRefund.ProviderTransactionId is null
                        ? providerPaymentMatches
                        : string.IsNullOrWhiteSpace(row.PaymentTransactionId) ||
                          string.Equals(row.PaymentTransactionId, paymentRefund.ProviderTransactionId, StringComparison.Ordinal);
                    var matches = amount.HasValue &&
                        decimal.Round(amount.Value, 2, MidpointRounding.AwayFromZero) ==
                        decimal.Round(paymentRefund.Amount, 2, MidpointRounding.AwayFromZero) &&
                        string.Equals(row.Currency, paymentRefund.Currency, StringComparison.OrdinalIgnoreCase) &&
                        providerPaymentMatches && transactionMatches;
                    var refundStatusMatches = paymentRefund.Status == PaymentRefundStatus.Succeeded;
                    var finalMatches = matches && refundStatusMatches;
                    return new(finalMatches ? "Matched" : "Discrepancy",
                        paymentRefund.PaymentId.Value, null, paymentRefund.Id, paymentRefund.Amount,
                        !refundStatusMatches
                            ? "iyzico report contains the refund, but the internal refund is not marked succeeded; manual completion is required."
                            : matches
                                ? "Refund matched by refund conversation ID."
                                : "Refund amount, currency or item transaction ID differs.");
                }

                var sellerRefund = await db.SellerPlanRefunds.AsNoTracking()
                    .FirstOrDefaultAsync(x => x.IdempotencyKey == refundKey, ct);
                if (sellerRefund is not null)
                {
                    var amount = row.Price ?? row.PaidPrice;
                    var sellerPlanPayment = await db.SellerPlanPayments.AsNoTracking()
                        .FirstOrDefaultAsync(x => x.Id == sellerRefund.SellerPlanPaymentId, ct);
                    var providerPaymentMatches = string.IsNullOrWhiteSpace(row.ProviderPaymentId) ||
                        (sellerPlanPayment is not null && string.Equals(
                            row.ProviderPaymentId, sellerPlanPayment.ProviderPaymentId, StringComparison.Ordinal));
                    var matches = amount.HasValue &&
                        decimal.Round(amount.Value, 2, MidpointRounding.AwayFromZero) ==
                        decimal.Round(sellerRefund.Amount, 2, MidpointRounding.AwayFromZero) &&
                        string.Equals(row.Currency, sellerRefund.Currency, StringComparison.OrdinalIgnoreCase) &&
                        providerPaymentMatches;
                    var refundStatusMatches = sellerRefund.Status == SellerPlanRefundStatus.Succeeded;
                    var finalMatches = matches && refundStatusMatches;
                    return new(finalMatches ? "Matched" : "Discrepancy",
                        null, sellerRefund.SellerPlanPaymentId, sellerRefund.Id, sellerRefund.Amount,
                        !refundStatusMatches
                            ? "iyzico report contains the Seller Pro refund, but the internal refund is not marked succeeded; manual completion is required."
                            : matches
                                ? "Seller Pro refund matched by refund conversation ID."
                                : "Seller Pro refund amount or currency differs.");
                }
            }

            return new("Unmatched", null, null, null, null,
                "No internal refund record matched the iyzico refund conversation ID.");
        }

        if (!Guid.TryParse(row.ConversationId, out var conversationGuid))
            return new("Unmatched", null, null, null, null,
                "The conversation ID is not a Pazora payment identifier.");

        var payment = await db.Payments.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == PaymentId.Create(conversationGuid), ct);
        if (payment is not null)
        {
            if (!string.IsNullOrWhiteSpace(row.ProviderPaymentId) &&
                !string.Equals(payment.ProviderPaymentId, row.ProviderPaymentId, StringComparison.Ordinal))
                return new("Discrepancy", payment.Id.Value, null, null, payment.Amount.Amount,
                    "iyzico payment ID does not match the internal payment.");

            if (!string.Equals(payment.Amount.Currency.ToString(), row.Currency, StringComparison.OrdinalIgnoreCase))
                return new("Discrepancy", payment.Id.Value, null, null, payment.Amount.Amount,
                    "Payment currency does not match the settlement row.");

            var item = payment.GetProviderTransactions().FirstOrDefault(x =>
                !string.IsNullOrWhiteSpace(row.PaymentTransactionId) &&
                string.Equals(x.PaymentTransactionId, row.PaymentTransactionId, StringComparison.Ordinal));
            decimal? expected;
            if (item is not null)
            {
                expected = item.PaidPrice;
                var priceMatches = !row.Price.HasValue ||
                    decimal.Round(row.Price.Value, 2, MidpointRounding.AwayFromZero) ==
                    decimal.Round(item.Price, 2, MidpointRounding.AwayFromZero);
                var paidPriceMatches = !row.PaidPrice.HasValue ||
                    decimal.Round(row.PaidPrice.Value, 2, MidpointRounding.AwayFromZero) ==
                    decimal.Round(item.PaidPrice, 2, MidpointRounding.AwayFromZero);
                return new(priceMatches && paidPriceMatches ? "Matched" : "Discrepancy",
                    payment.Id.Value, null, null, expected,
                    priceMatches && paidPriceMatches
                        ? "B2C item transaction matched."
                        : "B2C item price differs from the persisted iyzico transaction.");
            }

            if (payment.OrderId.HasValue && !payment.PurchaseOrderId.HasValue)
                return new("Unmatched", payment.Id.Value, null, null, null,
                    "Legacy B2C payment has no persisted item transaction ID; it requires manual reconciliation.");

            expected = payment.Amount.Amount;
            var amount = row.PaidPrice ?? row.Price;
            var amountMatches = amount.HasValue &&
                decimal.Round(amount.Value, 2, MidpointRounding.AwayFromZero) ==
                decimal.Round(expected.Value, 2, MidpointRounding.AwayFromZero);
            return new(amountMatches ? "Matched" : "Discrepancy",
                payment.Id.Value, null, null, expected,
                amountMatches ? "Single-payment transaction matched." : "Payment amount differs from the settlement row.");
        }

        var sellerPayment = await db.SellerPlanPayments.AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == conversationGuid, ct);
        if (sellerPayment is not null)
        {
            if (!string.IsNullOrWhiteSpace(row.ProviderPaymentId) &&
                !string.Equals(sellerPayment.ProviderPaymentId, row.ProviderPaymentId, StringComparison.Ordinal))
                return new("Discrepancy", null, sellerPayment.Id, null, sellerPayment.Amount,
                    "Seller Pro provider payment ID does not match.");
            var amount = row.PaidPrice ?? row.Price;
            var matches = amount.HasValue &&
                decimal.Round(amount.Value, 2, MidpointRounding.AwayFromZero) ==
                decimal.Round(sellerPayment.Amount, 2, MidpointRounding.AwayFromZero) &&
                string.Equals(row.Currency, sellerPayment.Currency, StringComparison.OrdinalIgnoreCase);
            return new(matches ? "Matched" : "Discrepancy",
                null, sellerPayment.Id, null, sellerPayment.Amount,
                matches ? "Seller Pro payment matched." : "Seller Pro amount or currency differs.");
        }

        return new("Unmatched", null, null, null, null,
            "No internal B2C, B2B or Seller Pro payment matched this conversation ID.");
    }

    private static string? NormalizeIdempotencyKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        return Guid.TryParse(value, out var guid) ? guid.ToString("N") : value.Trim();
    }

    private static object ToBatchSummary(IyzicoSettlementBatch batch) => new
    {
        batch.Id,
        batch.FileName,
        batch.FileSha256,
        batch.Currency,
        batch.NetAmount,
        batch.TotalMerchantPayoutAmount,
        batch.SettlementReferenceCode,
        batch.BankReferenceCode,
        batch.BankName,
        batch.SettlementDateUtc,
        batch.RowCount,
        batch.MatchedCount,
        batch.UnmatchedCount,
        batch.DiscrepancyCount,
        batch.ProviderReconciliationStatus,
        batch.BankReconciliationStatus,
        batch.BankStatementReference,
        batch.BankStatementAmount,
        batch.BankStatementCurrency,
        batch.BankStatementDateUtc,
        batch.ImportedAtUtc
    };

    private sealed record SettlementMatchResult(
        string Status,
        Guid? PaymentId,
        Guid? SellerPlanPaymentId,
        Guid? RefundId,
        decimal? ExpectedAmount,
        string Note);
}

public sealed record ConfirmBankSettlementMatchRequest(
    string BankReferenceCode,
    decimal Amount,
    string Currency,
    DateTime StatementDateUtc);
