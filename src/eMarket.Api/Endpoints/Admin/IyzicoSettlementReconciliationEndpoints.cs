using System.Security.Cryptography;
using System.Text;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Reports.SettlementReconciliation;
using eMarket.Domain.Revenue;
using eMarket.SharedKernel.Constants;
using Microsoft.EntityFrameworkCore;

namespace eMarket.Api.Endpoints.Admin;

public static partial class IyzicoSettlementReconciliationEndpoints
{
    private const long MaxFileSizeBytes = 10 * 1024 * 1024;

    public static IEndpointRouteBuilder MapIyzicoSettlementReconciliationEndpoints(
        this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/admin/revenue/settlements")
            .RequireAuthorization(policy => policy.RequireRole(Roles.Admin, Roles.SuperAdmin))
            .WithTags("Admin Revenue Reconciliation");

        group.MapPost("/iyzico/import", ImportAsync)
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
            var ids = batches.Select(x => x.Id).ToArray();
            var counts = await db.IyzicoSettlementLines.AsNoTracking()
                .Where(x => ids.Contains(x.BatchId) && x.MatchStatus == "FinanciallyReconciled")
                .GroupBy(x => x.BatchId).Select(g => new { Id = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.Id, x => x.Count, ct);
            return Results.Ok(batches.Select(b => ToBatchSummary(b, counts.GetValueOrDefault(b.Id))));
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

            return Results.Ok(new { Batch = ToBatchSummary(batch, lines.Count(x => x.FinanciallyReconciled)), Lines = lines });
        })
        .WithName("GetIyzicoSettlementBatch");

        group.MapPost("/{batchId:guid}/bank-match", async Task<IResult> (
            Guid batchId,
            ConfirmBankSettlementMatchRequest request,
            IBusinessDbContext db,
            CancellationToken ct) =>
        {
            if (string.IsNullOrWhiteSpace(request.BankReferenceCode) ||
                request.Amount < 0 || decimal.Round(request.Amount, 2) != request.Amount ||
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
            return Results.Ok(await SummaryAsync(batch, db, ct));
        })
        .WithName("ConfirmBankSettlementMatch");

        return app;
    }

    public static async Task<IResult> ImportAsync(
        IFormFile file,
        ICurrentUser currentUser,
        IBusinessDbContext db,
        CancellationToken ct)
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
            return Results.Ok(new { Duplicate = true, Batch = await SummaryAsync(existingBatch, db, ct) });

        var summary = parsed.Summary;
        if (summary is not null && (HasFractionalCent(summary.TotalMerchantPayoutAmount) || HasFractionalCent(summary.NetAmount)))
            return Results.BadRequest(new { Error = "Settlement totals must have at most two decimal places." });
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

        var duplicates = parsed.Rows.GroupBy(RowIdentity).Where(g => g.Count() > 1)
            .Select(g => g.Key).ToHashSet();
        foreach (var row in parsed.Rows)
        {
            var match = duplicates.Contains(RowIdentity(row))
                ? Review("Repeated settlement reference in the same report.")
                : !string.Equals(row.Currency, currency, StringComparison.OrdinalIgnoreCase) ||
                  (batch.SettlementReferenceCode != null && row.SettlementReferenceCode != null &&
                   row.SettlementReferenceCode != batch.SettlementReferenceCode)
                    ? Review("Settlement currency or reference differs from the batch.")
                    : await MatchRowAsync(row, db, ct);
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
                match.Note, row.RefundConversationId);

            lines.Add(line);
            switch (match.Status)
            {
                case "ProviderMatched":
                case "FinanciallyReconciled":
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
                return Results.Ok(new { Duplicate = true, Batch = await SummaryAsync(duplicate, db, ct) });
            throw;
        }

        return Results.Created(
            $"/api/admin/revenue/settlements/{batch.Id}",
            new { Duplicate = false, Batch = ToBatchSummary(batch, lines.Count(x => x.FinanciallyReconciled)) });
    }

    private static bool HasFractionalCent(decimal? amount) =>
        amount.HasValue && decimal.Round(amount.Value, 2) != amount.Value;

    private static string? NormalizeIdempotencyKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        return Guid.TryParse(value, out var guid) ? guid.ToString("N") : value.Trim();
    }

    private static async Task<object> SummaryAsync(IyzicoSettlementBatch batch, IBusinessDbContext db, CancellationToken ct) =>
        ToBatchSummary(batch, await db.IyzicoSettlementLines.AsNoTracking()
            .CountAsync(x => x.BatchId == batch.Id && x.MatchStatus == "FinanciallyReconciled", ct));

    private static object ToBatchSummary(IyzicoSettlementBatch batch, int financialCount) => new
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
        FinanciallyReconciledCount = financialCount,
        FinanciallyReconciled = batch.IsFinanciallyReconciled(financialCount),
        FinalSettlementCompleted = batch.IsFinalSettlementCompleted(financialCount),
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
