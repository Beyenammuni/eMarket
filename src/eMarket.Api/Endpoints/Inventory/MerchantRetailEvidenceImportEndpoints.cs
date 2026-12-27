using System.Globalization;
using System.Text;
using eMarket.Api.Common.Authorization;
using eMarket.Application.AI.Retail;
using eMarket.Application.Common.Constants;

namespace eMarket.Api.Endpoints.Inventory;

/// <summary>
/// Bounded, row-oriented CSV ingestion for merchant retail evidence.
/// Rows are independently idempotent; the response reports partial acceptance explicitly.
/// </summary>
public static class MerchantRetailEvidenceImportEndpoints
{
    private const long MaxFileBytes = 10 * 1024 * 1024;
    private const int MaxDataRows = 10_000;
    private const int MaxReportedErrors = 100;

    public static IEndpointRouteBuilder MapMerchantRetailEvidenceImportEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/seller/ai/retail-evidence/{businessId:guid}/imports/{dataset}",
            async (Guid businessId, string dataset, IFormFile? file,
                MerchantRetailEvidenceService service, CancellationToken ct) =>
            {
                if (businessId == Guid.Empty)
                    return Results.BadRequest(new { Error = "A valid businessId is required." });
                if (file is null || file.Length == 0)
                    return Results.BadRequest(new { Error = "Upload a non-empty CSV file." });
                if (file.Length > MaxFileBytes)
                    return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                if (!string.Equals(Path.GetExtension(file.FileName), ".csv", StringComparison.OrdinalIgnoreCase))
                    return Results.BadRequest(new { Error = "Only .csv files are accepted." });

                var normalizedDataset = dataset.Trim().ToLowerInvariant();
                if (normalizedDataset is not ("closeouts" or "sales" or "availability" or "unfulfilled-demand"))
                    return Results.BadRequest(new { Error = "dataset must be closeouts, sales, availability, or unfulfilled-demand." });

                try
                {
                    await using var stream = file.OpenReadStream();
                    using var reader = new StreamReader(stream, new UTF8Encoding(false, true), detectEncodingFromByteOrderMarks: true);
                    var csvText = await reader.ReadToEndAsync(ct);\n                    var records = CsvRecords.Parse(csvText, MaxDataRows + 1);
                    if (records.Count < 2)
                        return Results.BadRequest(new { Error = "CSV must contain a header and at least one data row." });

                    var headers = records[0].Select(x => x.Trim().TrimStart('\uFEFF').ToLowerInvariant()).ToArray();
                    if (headers.Length != headers.Distinct(StringComparer.Ordinal).Count())
                        return Results.BadRequest(new { Error = "CSV contains duplicate column names." });

                    var expected = ExpectedHeaders(normalizedDataset);
                    var missing = expected.Where(x => !headers.Contains(x, StringComparer.Ordinal)).ToArray();
                    if (missing.Length > 0)
                        return Results.BadRequest(new { Error = "CSV is missing required columns.", MissingColumns = missing });

                    var accepted = 0;
                    var rejected = 0;
                    var errors = new List<object>();
                    for (var index = 1; index < records.Count; index++)
                    {
                        ct.ThrowIfCancellationRequested();
                        var rowNumber = index + 1;
                        try
                        {
                            var values = records[index];
                            if (values.Count != headers.Length)
                                throw new FormatException($"Expected {headers.Length} fields but found {values.Count}.");
                            var row = headers.Select((name, i) => (name, value: values[i].Trim()))
                                .ToDictionary(x => x.name, x => x.value, StringComparer.Ordinal);
                            if (row.TryGetValue("business_id", out var businessText) &&
                                Guid.Parse(businessText) != businessId)
                                throw new FormatException("business_id does not match the URL businessId.");

                            var branchId = Guid.Parse(Required(row, "branch_id"));
                            switch (normalizedDataset)
                            {
                                case "closeouts":
                                    await service.RecordDailyCloseoutAsync(
                                        businessId, branchId, DateOnly.Parse(Required(row, "business_date"), CultureInfo.InvariantCulture),
                                        Required(row, "time_zone_id"), Required(row, "source"), Required(row, "idempotency_key"),
                                        UtcDateTime(row, "closed_at_utc"), Optional(row, "reconciliation_status") ?? "Reconciled",
                                        Optional(row, "external_reference"), ct);
                                    break;
                                case "sales":
                                    await service.RecordDailySalesObservationAsync(
                                        businessId, branchId, Guid.Parse(Required(row, "product_id")), OptionalGuid(row, "variant_id"),
                                        DateOnly.Parse(Required(row, "business_date"), CultureInfo.InvariantCulture),
                                        Int(row, "units_sold"), Int(row, "returned_units"), Int(row, "cancelled_units"),
                                        Decimal(row, "gross_revenue"), Decimal(row, "net_revenue"), Decimal(row, "discount_amount"),
                                        Required(row, "currency"), Bool(row, "is_complete"), Bool(row, "is_explicit_zero_sales"),
                                        Required(row, "source"), Required(row, "source_record_key"), UtcDateTime(row, "observed_at_utc"),
                                        OptionalGuid(row, "closeout_id"), ct);
                                    break;
                                case "availability":
                                    await service.RecordAvailabilityAsync(
                                        businessId, branchId, Guid.Parse(Required(row, "product_id")), OptionalGuid(row, "variant_id"),
                                        UtcDateTime(row, "captured_at_utc"), Int(row, "on_hand_units"), Int(row, "reserved_units"),
                                        Int(row, "unavailable_units"), Int(row, "sellable_units"), Required(row, "source"),
                                        Required(row, "source_record_key"), ct);
                                    break;
                                case "unfulfilled-demand":
                                    await service.RecordUnfulfilledDemandAsync(
                                        businessId, branchId, Guid.Parse(Required(row, "product_id")), OptionalGuid(row, "variant_id"),
                                        UtcDateTime(row, "occurred_at_utc"), Int(row, "requested_units"), Int(row, "fulfilled_units"),
                                        Int(row, "unavailable_units"), Required(row, "reason"), Required(row, "source"),
                                        Required(row, "source_event_key"), ct);
                                    break;
                            }
                            accepted++;
                        }
                        catch (Exception ex) when (ex is FormatException or ArgumentException or InvalidOperationException or KeyNotFoundException)
                        {
                            rejected++;
                            if (errors.Count < MaxReportedErrors)
                                errors.Add(new { Row = rowNumber, Error = ex.Message });
                        }
                    }

                    return Results.Ok(new
                    {
                        Dataset = normalizedDataset,
                        TotalRows = records.Count - 1,
                        AcceptedRows = accepted,
                        RejectedRows = rejected,
                        IsPartial = accepted > 0 && rejected > 0,
                        Errors = errors,
                        ErrorsTruncated = rejected > errors.Count
                    });
                }
                catch (DecoderFallbackException)
                {
                    return Results.BadRequest(new { Error = "CSV must be valid UTF-8 text." });
                }
                catch (FormatException ex)
                {
                    return Results.BadRequest(new { Error = "Invalid CSV structure.", Detail = ex.Message });
                }
                catch (InvalidOperationException ex) when (ex.Message.Contains("CSV", StringComparison.OrdinalIgnoreCase))
                {
                    return Results.BadRequest(new { Error = ex.Message });
                }
            })
            .RequireAuthorization()
            .DisableAntiforgery()
            .RequireSellerPlanFeature(SellerPlanFeatureCodes.AI.DemandForecasting)
            .WithTags("Seller AI", "Retail Evidence")
            .WithName("ImportMerchantRetailEvidenceCsv");
        return app;
    }

    private static string[] ExpectedHeaders(string dataset) => dataset switch
    {
        "closeouts" => ["business_id", "branch_id", "business_date", "time_zone_id", "source", "idempotency_key", "closed_at_utc"],
        "sales" => ["business_id", "branch_id", "product_id", "variant_id", "business_date", "units_sold", "returned_units", "cancelled_units", "gross_revenue", "net_revenue", "discount_amount", "currency", "is_complete", "is_explicit_zero_sales", "source", "source_record_key", "observed_at_utc", "closeout_id"],
        "availability" => ["business_id", "branch_id", "product_id", "variant_id", "captured_at_utc", "on_hand_units", "reserved_units", "unavailable_units", "sellable_units", "source", "source_record_key"],
        _ => ["business_id", "branch_id", "product_id", "variant_id", "occurred_at_utc", "requested_units", "fulfilled_units", "unavailable_units", "reason", "source", "source_event_key"]
    };

    private static string Required(Dictionary<string, string> row, string key) =>
        row.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value : throw new FormatException($"Required value '{key}' is empty.");

    private static string? Optional(Dictionary<string, string> row, string key) =>
        row.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    private static Guid? OptionalGuid(Dictionary<string, string> row, string key) =>
        Optional(row, key) is { } value ? Guid.Parse(value) : null;

    private static int Int(Dictionary<string, string> row, string key) =>
        int.Parse(Required(row, key), NumberStyles.Integer, CultureInfo.InvariantCulture);

    private static decimal Decimal(Dictionary<string, string> row, string key) =>
        decimal.Parse(Required(row, key), NumberStyles.Number, CultureInfo.InvariantCulture);

    private static bool Bool(Dictionary<string, string> row, string key) =>
        bool.Parse(Required(row, key));

    private static DateTime UtcDateTime(Dictionary<string, string> row, string key)
    {
        var value = DateTime.Parse(Required(row, key), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        if (value.Kind != DateTimeKind.Utc)
            throw new FormatException($"'{key}' must be a UTC timestamp ending in Z.");
        return value;
    }
}

/// <summary>RFC-4180-compatible parser for bounded UTF-8 uploads.</summary>
internal static class CsvRecords
{
    public static List<List<string>> Parse(string input, int maxRecords)
    {
        var records = new List<List<string>>();
        var fields = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        var afterQuote = false;

        for (var i = 0; i < input.Length; i++)
        {
            var ch = input[i];
            if (inQuotes)
            {
                if (ch == '"')
                {
                    if (i + 1 < input.Length && input[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                        afterQuote = true;
                    }
                }
                else field.Append(ch);
                continue;
            }

            if (afterQuote && ch is not (',' or '\\r' or '\\n' or ' ' or '\\t'))
                throw new FormatException("Unexpected character after a quoted CSV field.");

            if (ch == '"' && field.Length == 0 && !afterQuote)
            {
                inQuotes = true;
                continue;
            }

            if (ch == ',')
            {
                fields.Add(field.ToString());
                field.Clear();
                afterQuote = false;
                continue;
            }

            if (ch is '\\r' or '\\n')
            {
                if (ch == '\\r' && i + 1 < input.Length && input[i + 1] == '\\n') i++;
                fields.Add(field.ToString());
                field.Clear();
                afterQuote = false;
                records.Add(fields);
                fields = [];
                if (records.Count > maxRecords)
                    throw new InvalidOperationException("CSV exceeds the maximum row count.");
                continue;
            }

            if (afterQuote && char.IsWhiteSpace(ch)) continue;
            field.Append(ch);
            afterQuote = false;
        }

        if (inQuotes)
            throw new FormatException("CSV contains an unterminated quoted field.");

        if (fields.Count > 0 || field.Length > 0 || afterQuote)
        {
            fields.Add(field.ToString());
            records.Add(fields);
        }

        if (records.Count > maxRecords)
            throw new InvalidOperationException("CSV exceeds the maximum row count.");
        return records;
    }
}
