namespace eMarket.Domain.Revenue;

public enum PlatformRevenueCategory
{
    B2CMarketplaceCommission = 1,
    B2BSupplierCommission = 2,
    SellerProSubscription = 3,
    LogisticsServiceFee = 4,
    AdvancedAnalyticsSubscription = 5
}

public enum PlatformRevenueEntryKind
{
    Recognition = 1,
    Reversal = 2,
    Adjustment = 3
}

/// <summary>
/// Append-only record of platform revenue recognition or its financial reversal.
/// Gross transaction value is informational; PlatformRevenueAmount is Pazora's
/// recognized income. Provider settlement is tracked separately.
/// </summary>
public sealed class PlatformRevenueLedgerEntry
{
    private PlatformRevenueLedgerEntry() { }

    public Guid Id { get; private set; }
    public PlatformRevenueCategory Category { get; private set; }
    public PlatformRevenueEntryKind Kind { get; private set; }
    public string SourceType { get; private set; } = string.Empty;
    public Guid SourceId { get; private set; }
    public Guid? BusinessId { get; private set; }
    public decimal GrossTransactionAmount { get; private set; }
    public decimal PlatformRevenueAmount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public string IdempotencyKey { get; private set; } = string.Empty;
    public string? Provider { get; private set; }
    public string? ProviderReference { get; private set; }
    public Guid? PaymentRefundId { get; private set; }
    public Guid? OriginalEntryId { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static PlatformRevenueLedgerEntry Recognize(
        PlatformRevenueCategory category,
        string sourceType,
        Guid sourceId,
        Guid? businessId,
        decimal grossTransactionAmount,
        decimal platformRevenueAmount,
        string currency,
        string idempotencyKey,
        string? provider,
        string? providerReference,
        DateTime createdAtUtc)
    {
        Validate(sourceType, sourceId, grossTransactionAmount, platformRevenueAmount,
            currency, idempotencyKey, createdAtUtc);
        if (platformRevenueAmount <= 0 || platformRevenueAmount > grossTransactionAmount)
            throw new ArgumentOutOfRangeException(nameof(platformRevenueAmount));
        return new PlatformRevenueLedgerEntry
        {
            Id = Guid.NewGuid(),
            Category = category,
            Kind = PlatformRevenueEntryKind.Recognition,
            SourceType = sourceType.Trim(),
            SourceId = sourceId,
            BusinessId = businessId,
            GrossTransactionAmount = decimal.Round(grossTransactionAmount, 2, MidpointRounding.AwayFromZero),
            PlatformRevenueAmount = decimal.Round(platformRevenueAmount, 2, MidpointRounding.AwayFromZero),
            Currency = currency.Trim().ToUpperInvariant(),
            IdempotencyKey = idempotencyKey.Trim(),
            Provider = NormalizeOptional(provider),
            ProviderReference = NormalizeOptional(providerReference),
            CreatedAtUtc = createdAtUtc
        };
    }

    public static PlatformRevenueLedgerEntry Reverse(
        PlatformRevenueLedgerEntry original,
        decimal grossReversedAmount,
        decimal platformRevenueReversedAmount,
        string idempotencyKey,
        string? providerReference,
        DateTime createdAtUtc, Guid? paymentRefundId = null)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (original.Kind != PlatformRevenueEntryKind.Recognition)
            throw new ArgumentException("Only a recognition entry can be reversed.", nameof(original));
        Validate(original.SourceType, original.SourceId, grossReversedAmount,
            platformRevenueReversedAmount, original.Currency, idempotencyKey, createdAtUtc);
        if (grossReversedAmount > original.GrossTransactionAmount ||
            platformRevenueReversedAmount > original.PlatformRevenueAmount ||
            platformRevenueReversedAmount > grossReversedAmount)
            throw new ArgumentOutOfRangeException(nameof(platformRevenueReversedAmount));
        return new PlatformRevenueLedgerEntry
        {
            Id = Guid.NewGuid(),
            Category = original.Category,
            Kind = PlatformRevenueEntryKind.Reversal,
            SourceType = original.SourceType,
            SourceId = original.SourceId,
            BusinessId = original.BusinessId,
            GrossTransactionAmount = decimal.Round(grossReversedAmount, 2, MidpointRounding.AwayFromZero),
            PlatformRevenueAmount = decimal.Round(platformRevenueReversedAmount, 2, MidpointRounding.AwayFromZero),
            Currency = original.Currency,
            IdempotencyKey = idempotencyKey.Trim(),
            Provider = original.Provider,
            ProviderReference = NormalizeOptional(providerReference),
            OriginalEntryId = original.Id,
            PaymentRefundId = paymentRefundId,
            CreatedAtUtc = createdAtUtc
        };
    }

    private static void Validate(
        string sourceType, Guid sourceId, decimal gross, decimal revenue,
        string currency, string idempotencyKey, DateTime createdAtUtc)
    {
        if (string.IsNullOrWhiteSpace(sourceType) || sourceType.Trim().Length > 50)
            throw new ArgumentException("A source type of at most 50 characters is required.", nameof(sourceType));
        if (sourceId == Guid.Empty) throw new ArgumentException("A source ID is required.", nameof(sourceId));
        if (gross <= 0 || revenue < 0 || revenue > gross)
            throw new ArgumentOutOfRangeException(nameof(gross));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new ArgumentException("A three-letter currency is required.", nameof(currency));
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length > 120)
            throw new ArgumentException("An idempotency key of at most 120 characters is required.", nameof(idempotencyKey));
        if (createdAtUtc.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Timestamp must be UTC.", nameof(createdAtUtc));
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
