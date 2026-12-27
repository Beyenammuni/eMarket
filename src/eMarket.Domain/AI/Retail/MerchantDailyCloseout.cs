namespace eMarket.Domain.AI.Retail;

/// <summary>
/// An auditable assertion that a branch's business day has been reconciled.
/// A closeout does not imply that every product sold zero units; product-level
/// observations must still be supplied explicitly.
/// </summary>
public sealed class MerchantDailyCloseout
{
    private MerchantDailyCloseout() { }

    private MerchantDailyCloseout(
        Guid id, Guid businessId, Guid branchId, DateOnly businessDate,
        string timeZoneId, string source, string idempotencyKey,
        Guid? closedByUserId, DateTime closedAtUtc, string reconciliationStatus,
        string? externalReference)
    {
        Id = id;
        BusinessId = businessId;
        BranchId = branchId;
        BusinessDate = businessDate;
        TimeZoneId = timeZoneId;
        Source = source;
        IdempotencyKey = idempotencyKey;
        ClosedByUserId = closedByUserId;
        ClosedAtUtc = closedAtUtc;
        ReconciliationStatus = reconciliationStatus;
        ExternalReference = externalReference;
    }

    public Guid Id { get; private set; }
    public Guid BusinessId { get; private set; }
    public Guid BranchId { get; private set; }
    public DateOnly BusinessDate { get; private set; }
    public string TimeZoneId { get; private set; } = string.Empty;
    public string Source { get; private set; } = string.Empty;
    public string IdempotencyKey { get; private set; } = string.Empty;
    public Guid? ClosedByUserId { get; private set; }
    public DateTime ClosedAtUtc { get; private set; }
    public string ReconciliationStatus { get; private set; } = string.Empty;
    public string? ExternalReference { get; private set; }

    public static MerchantDailyCloseout Create(
        Guid businessId, Guid branchId, DateOnly businessDate,
        string timeZoneId, string source, string idempotencyKey,
        DateTime closedAtUtc, Guid? closedByUserId = null,
        string reconciliationStatus = "Reconciled",
        string? externalReference = null)
    {
        if (businessId == Guid.Empty) throw new ArgumentException("Business is required.", nameof(businessId));
        if (branchId == Guid.Empty) throw new ArgumentException("Branch is required.", nameof(branchId));
        if (string.IsNullOrWhiteSpace(timeZoneId) || timeZoneId.Length > 100)
            throw new ArgumentException("A valid business time zone is required.", nameof(timeZoneId));
        TimeZoneInfo timeZone;
        try { timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId.Trim()); }
        catch (TimeZoneNotFoundException) { throw new ArgumentException("The business time zone is not recognized.", nameof(timeZoneId)); }
        catch (InvalidTimeZoneException) { throw new ArgumentException("The business time zone is invalid.", nameof(timeZoneId)); }
        if (string.IsNullOrWhiteSpace(source) || source.Length > 30)
            throw new ArgumentException("A closeout source is required.", nameof(source));
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 150)
            throw new ArgumentException("An idempotency key is required.", nameof(idempotencyKey));
        if (closedAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Closeout timestamp must be UTC.", nameof(closedAtUtc));
        var localCloseoutDate = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(closedAtUtc, timeZone));
        if (localCloseoutDate < businessDate)
            throw new ArgumentException("Closeout cannot occur before the stated business date.", nameof(closedAtUtc));
        if (reconciliationStatus is not ("Reconciled" or "Pending" or "Exception"))
            throw new ArgumentException("Unsupported reconciliation status.", nameof(reconciliationStatus));
        if (externalReference?.Length > 200)
            throw new ArgumentException("External reference is too long.", nameof(externalReference));

        return new MerchantDailyCloseout(Guid.NewGuid(), businessId, branchId,
            businessDate, timeZoneId.Trim(), source.Trim(), idempotencyKey.Trim(),
            closedByUserId, closedAtUtc, reconciliationStatus, externalReference?.Trim());
    }
}
