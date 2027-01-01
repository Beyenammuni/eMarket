using System.Globalization;
using System.Text;

namespace eMarket.Application.Reports.SettlementReconciliation;

public sealed record IyzicoSettlementCsvRow(
    int RowNumber,
    DateTime? TransactionDateUtc,
    string TransactionType,
    string? TransactionStatus,
    string? PaymentTransactionId,
    string? ProviderPaymentId,
    string? ConversationId,
    string? RefundConversationId,
    string Currency,
    decimal? Price,
    decimal? PaidPrice,
    decimal? IyzicoCommissionFee,
    decimal? SettlementAmount,
    decimal? SubMerchantPayout,
    string? SettlementReferenceCode,
    DateTime? SettlementDateUtc);

public sealed record IyzicoSettlementCsvSummary(
    string Currency,
    decimal? NetAmount,
    decimal? TotalMerchantPayoutAmount,
    string? SettlementReferenceCode,
    string? BankReferenceCode,
    string? BankName,
    DateTime? SettlementDateUtc);

public sealed record IyzicoSettlementCsvParseResult(
    IReadOnlyList<IyzicoSettlementCsvRow> Rows,
    IyzicoSettlementCsvSummary? Summary);

public static class IyzicoSettlementCsvParser
{
    public static IyzicoSettlementCsvParseResult Parse(string csv)
    {
        if (string.IsNullOrWhiteSpace(csv))
            throw new FormatException("The settlement CSV file is empty.");
        if (csv.Length > 10_000_000)
            throw new FormatException("The settlement CSV file exceeds the 10 MB limit.");

        var records = ParseRecords(csv);
        var headerIndex = records.FindIndex(record =>
            record.Any(cell => IsHeader(cell, "paymentTxId", "paymentTransactionId")) &&
            record.Any(cell => IsHeader(cell, "conversationId")));
        if (headerIndex < 0)
            throw new FormatException("The file does not contain the required iyzico settlement transaction headers.");

        var headers = BuildHeaders(records[headerIndex]);
        Dictionary<string, int>? summaryHeaders = null;

        var rows = new List<IyzicoSettlementCsvRow>();
        IyzicoSettlementCsvSummary? summary = null;

        for (var i = headerIndex + 1; i < records.Count; i++)
        {
            var record = records[i];
            if (record.All(string.IsNullOrWhiteSpace))
                continue;

            if (record.Any(cell => IsHeader(cell, "totalMerchantPayoutAmount")) &&
                record.Any(cell => IsHeader(cell, "bankReferenceCode")))
            {
                summaryHeaders = BuildHeaders(record);
                continue;
            }

            if (summaryHeaders is not null)
            {
                var summaryCurrency = Get(record, summaryHeaders,
                    "settlementCurrency", "transactionCurrency", "currency");
                if (!string.IsNullOrWhiteSpace(summaryCurrency))
                {
                    if (summaryCurrency.Trim().Length != 3)
                        throw new FormatException("The settlement summary contains an invalid currency.");
                    if (summary is not null) throw new FormatException("Multiple settlement summaries require separate reports.");
                    summary = new IyzicoSettlementCsvSummary(
                        summaryCurrency,
                        ParseDecimal(Get(record, summaryHeaders, "netAmount", "AmountSettlementTotal")),
                        ParseDecimal(Get(record, summaryHeaders, "totalMerchantPayoutAmount", "MerchantPayoutTotal")),
                        Get(record, summaryHeaders, "settlementReferenceCode"),
                        Get(record, summaryHeaders, "bankReferenceCode"),
                        Get(record, summaryHeaders, "bankName"),
                        ParseDate(Get(record, summaryHeaders, "settlementResolveDate", "settlementDate")));
                    summaryHeaders = null;
                    continue;
                }
            }

            var paymentTransactionId = Get(record, headers, "paymentTxId", "paymentTransactionId");
            var conversationId = Get(record, headers, "conversationId");
            var refundConversationId = Get(record, headers, "refundConversationId");
            if (refundConversationId?.Length > 120)
                throw new FormatException($"Refund conversation ID on row {i + 1} exceeds 120 characters.");
            var hasSummary = HasValue(record, headers, "totalMerchantPayoutAmount") ||
                             HasValue(record, headers, "bankReferenceCode") ||
                             HasValue(record, headers, "netAmount");

            if (string.IsNullOrWhiteSpace(paymentTransactionId) &&
                string.IsNullOrWhiteSpace(refundConversationId) && string.IsNullOrWhiteSpace(conversationId) &&
                hasSummary)
            {
                var summaryCurrency = Get(record, headers, "settlementCurrency", "transactionCurrency", "currency");
                if (string.IsNullOrWhiteSpace(summaryCurrency))
                    continue;
                if (summaryCurrency.Trim().Length != 3)
                    throw new FormatException("The settlement summary contains an invalid currency.");

                if (summary is not null) throw new FormatException("Multiple settlement summaries require separate reports.");
                summary = new IyzicoSettlementCsvSummary(
                    summaryCurrency,
                    ParseDecimal(Get(record, headers, "netAmount", "AmountSettlementTotal")),
                    ParseDecimal(Get(record, headers, "totalMerchantPayoutAmount", "MerchantPayoutTotal")),
                    Get(record, headers, "settlementReferenceCode"),
                    Get(record, headers, "bankReferenceCode"),
                    Get(record, headers, "bankName"),
                    ParseDate(Get(record, headers, "settlementResolveDate", "settlementDate")));
                continue;
            }

            if (string.IsNullOrWhiteSpace(paymentTransactionId) &&
                string.IsNullOrWhiteSpace(refundConversationId) && string.IsNullOrWhiteSpace(conversationId))
                continue;

            var transactionType = Get(record, headers, "transactionType", "transaction", "transactionStatus");
            var currency = Get(record, headers, "transactionCurrency", "currency", "settlementCurrency");
            if (string.IsNullOrWhiteSpace(transactionType))
                throw new FormatException($"Transaction row {i + 1} has no transaction type.");
            if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
                throw new FormatException($"Transaction row {i + 1} has no valid three-letter currency.");

            rows.Add(new IyzicoSettlementCsvRow(
                i + 1,
                ParseDate(Get(record, headers, "transactionDate")),
                transactionType.Trim().ToUpperInvariant(),
                Get(record, headers, "transactionStatus"),
                paymentTransactionId,
                Get(record, headers, "paymentId", "paymentGid"),
                conversationId,
                refundConversationId,
                currency,
                ParseDecimal(Get(record, headers, "price")),
                ParseDecimal(Get(record, headers, "paidPrice")),
                ParseDecimal(Get(record, headers, "iyziCommissionFee")),
                ParseDecimal(Get(record, headers, "settlementAmount", "settlementPriceTRY", "merchantPayoutAmount")),
                ParseDecimal(Get(record, headers, "subMerchantPayout", "subMerchantPayoutAmount")),
                Get(record, headers, "settlementReferenceCode"),
                ParseDate(Get(record, headers, "settlementResolveDate", "settlementDate"))));
        }

        if (rows.Count == 0)
            throw new FormatException("The iyzico settlement CSV contains no transaction rows.");

        return new IyzicoSettlementCsvParseResult(rows, summary);
    }

    private static List<List<string>> ParseRecords(string text)
    {
        var records = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var quoted = false;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (ch == '"')
            {
                if (quoted && i + 1 < text.Length && text[i + 1] == '"')
                {
                    field.Append('"');
                    i++;
                }
                else
                {
                    quoted = !quoted;
                }
            }
            else if (ch == ',' && !quoted)
            {
                row.Add(field.ToString());
                field.Clear();
            }
            else if ((ch == '\r' || ch == '\n') && !quoted)
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                    i++;
                row.Add(field.ToString());
                field.Clear();
                if (row.Any(x => !string.IsNullOrWhiteSpace(x)))
                    records.Add(row);
                row = new List<string>();
            }
            else
            {
                field.Append(ch);
            }
        }

        if (quoted)
            throw new FormatException("The settlement CSV contains an unterminated quoted field.");

        if (field.Length > 0 || row.Count > 0)
        {
            row.Add(field.ToString());
            if (row.Any(x => !string.IsNullOrWhiteSpace(x)))
                records.Add(row);
        }

        return records;
    }

    private static Dictionary<string, int> BuildHeaders(IReadOnlyList<string> record) =>
        record.Select((value, index) => (Name: value.Trim().TrimStart('\uFEFF'), Index: index))
            .Where(x => !string.IsNullOrWhiteSpace(x.Name))
            .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(x => x.Key, x => x.First().Index, StringComparer.OrdinalIgnoreCase);

    private static bool IsHeader(string value, params string[] names) =>
        names.Any(name => string.Equals(
            value.Trim().TrimStart('\uFEFF'),
            name,
            StringComparison.OrdinalIgnoreCase));

    private static string? Get(
        IReadOnlyList<string> record,
        IReadOnlyDictionary<string, int> headers,
        params string[] names)
    {
        foreach (var name in names)
        {
            if (headers.TryGetValue(name, out var index) &&
                index < record.Count &&
                !string.IsNullOrWhiteSpace(record[index]))
                return record[index].Trim();
        }

        return null;
    }

    private static bool HasValue(
        IReadOnlyList<string> record,
        IReadOnlyDictionary<string, int> headers,
        params string[] names) =>
        !string.IsNullOrWhiteSpace(Get(record, headers, names));

    private static decimal? ParseDecimal(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        if (decimal.TryParse(value.Trim(), NumberStyles.Number,
                CultureInfo.InvariantCulture, out var parsed))
            return parsed;
        throw new FormatException($"Invalid settlement amount '{value}'.");
    }

    private static DateTime? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        var trimmed = value.Trim();
        var formats = new[]
        {
            "yyyyMMddHHmmss",
            "yyyyMMddHHmm",
            "yyyyMMdd",
            "yyyy-MM-dd",
            "yyyy-MM-dd HH:mm:ss",
            "yyyy-MM-ddTHH:mm:ss",
            "dd.MM.yyyy",
            "dd.MM.yyyy HH:mm:ss"
        };
        if (DateTime.TryParseExact(trimmed, formats, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var exact))
            return DateTime.SpecifyKind(exact, DateTimeKind.Utc);

        if (DateTimeOffset.TryParse(trimmed, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var parsed))
            return parsed.UtcDateTime;

        if (long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out var unix))
        {
            try
            {
                if (trimmed.Length >= 13)
                    return DateTimeOffset.FromUnixTimeMilliseconds(unix).UtcDateTime;
                if (trimmed.Length == 10)
                    return DateTimeOffset.FromUnixTimeSeconds(unix).UtcDateTime;
            }
            catch (ArgumentOutOfRangeException)
            {
                // Fall through to a format error for unsupported numeric values.
            }
        }

        throw new FormatException($"Invalid settlement date '{value}'.");
    }
}
