namespace eMarket.Domain.Businesses.Entities;

public enum SellerPlanRefundStatus
{
    Pending = 1,
    Succeeded = 2,
    Failed = 3
}

/// <summary>
/// Durable provider refund attempt for a paid Seller Pro plan transaction.
/// </summary>
public sealed class SellerPlanRefund
{
    private SellerPlanRefund() { }

    public Guid Id { get; private set; }
    public Guid SellerPlanPaymentId { get; private set; }
    public decimal Amount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public string IdempotencyKey { get; private set; } = string.Empty;
    public SellerPlanRefundStatus Status { get; private set; }
    public string? ProviderReference { get; private set; }
    public string? ErrorCode { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }

    public static SellerPlanRefund CreatePending(
        Guid paymentId,
        decimal amount,
        string currency,
        string idempotencyKey,
        DateTime nowUtc)
    {
        if (paymentId == Guid.Empty)
            throw new ArgumentException("Seller plan payment ID is required.", nameof(paymentId));
        if (amount <= 0)
            throw new ArgumentOutOfRangeException(nameof(amount));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new ArgumentException("A three-letter currency is required.", nameof(currency));
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length > 120)
            throw new ArgumentException("An idempotency key of at most 120 characters is required.", nameof(idempotencyKey));
        EnsureUtc(nowUtc);

        return new SellerPlanRefund
        {
            Id = Guid.NewGuid(),
            SellerPlanPaymentId = paymentId,
            Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero),
            Currency = currency.Trim().ToUpperInvariant(),
            IdempotencyKey = idempotencyKey.Trim(),
            Status = SellerPlanRefundStatus.Pending,
            CreatedAtUtc = nowUtc
        };
    }

    public void MarkSucceeded(string providerReference, DateTime nowUtc)
    {
        EnsurePending();
        if (string.IsNullOrWhiteSpace(providerReference))
            throw new ArgumentException("Provider refund reference is required.", nameof(providerReference));
        EnsureUtc(nowUtc);
        ProviderReference = providerReference.Trim();
        Status = SellerPlanRefundStatus.Succeeded;
        CompletedAtUtc = nowUtc;
    }

    public void MarkFailed(string? errorCode, DateTime nowUtc)
    {
        EnsurePending();
        EnsureUtc(nowUtc);
        ErrorCode = string.IsNullOrWhiteSpace(errorCode) ? "ProviderRefundFailed" : errorCode.Trim();
        Status = SellerPlanRefundStatus.Failed;
        CompletedAtUtc = nowUtc;
    }

    private void EnsurePending()
    {
        if (Status != SellerPlanRefundStatus.Pending)
            throw new InvalidOperationException("Only pending seller plan refunds can be completed.");
    }

    private static void EnsureUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Timestamp must be UTC.", nameof(value));
    }
}
