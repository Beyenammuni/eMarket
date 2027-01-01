namespace eMarket.Domain.Payments;

public enum PaymentRefundStatus
{
    Pending = 1,
    Succeeded = 2,
    Failed = 3
}

/// <summary>
/// Durable record of a provider refund attempt. Pending records reserve refundable
/// balance while the provider result is being resolved; completed records are immutable.
/// </summary>
public sealed class PaymentRefund
{
    private PaymentRefund() { }

    public Guid Id { get; private set; }
    public PaymentId PaymentId { get; private set; }
    public Guid? AllocationId { get; private set; }
    public short? FingerprintVersion { get; private set; }
    public string? RequestFingerprint { get; private set; }
    public decimal Amount { get; private set; }
    public decimal PlatformCommissionReversalAmount { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public string IdempotencyKey { get; private set; } = string.Empty;
    public PaymentRefundStatus Status { get; private set; }
    public string? ProviderReference { get; private set; }
    public string? ProviderTransactionId { get; private set; }
    public string? ErrorCode { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }

    public static PaymentRefund Reserve(PaymentAllocation allocation, decimal amount, decimal reversal,
        string key, DateTime utc, string? transaction)
    {
        if (amount > allocation.GrossAmount || reversal > allocation.CommissionAmount ||
            decimal.Round(amount, 2) != amount || decimal.Round(reversal, 2) != reversal ||
            (allocation.PurchaseOrderId.HasValue != (transaction is null)) ||
            transaction is not null && (string.IsNullOrWhiteSpace(transaction) || transaction != transaction.Trim()))
            throw new ArgumentException("Invalid allocation reservation.");

        var refund = CreatePending(allocation.PaymentId.Value, amount, reversal, allocation.Currency, key, utc, transaction);
        refund.AllocationId = allocation.Id;
        refund.FingerprintVersion = 1;
        refund.RequestFingerprint = refund.FingerprintV1();
        return refund;
    }

    public bool MatchesAllocation(PaymentAllocation allocation) =>
        AllocationId == allocation.Id && PaymentId == allocation.PaymentId && Currency == allocation.Currency &&
        FingerprintVersion == 1 && RequestFingerprint == FingerprintV1();

    private string FingerprintV1()
    {
        var canonical = FormattableString.Invariant(
            $"v1|{PaymentId.Value:N}|{AllocationId:N}|{Amount:F2}|{Currency}|{ProviderTransactionId}");
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(canonical)));
    }

    public static PaymentRefund CreatePending(
        Guid paymentId,
        decimal amount,
        decimal platformCommissionReversalAmount,
        string currency,
        string idempotencyKey,
        DateTime nowUtc,
        string? providerTransactionId = null)
    {
        if (paymentId == Guid.Empty) throw new ArgumentException("Payment ID is required.", nameof(paymentId));
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        if (platformCommissionReversalAmount < 0 || platformCommissionReversalAmount > amount)
            throw new ArgumentOutOfRangeException(nameof(platformCommissionReversalAmount));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new ArgumentException("A three-letter currency is required.", nameof(currency));
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Trim().Length > 120)
            throw new ArgumentException("An idempotency key of at most 120 characters is required.", nameof(idempotencyKey));
        if (nowUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("Timestamp must be UTC.", nameof(nowUtc));

        return new PaymentRefund
        {
            Id = Guid.NewGuid(),
            PaymentId = PaymentId.Create(paymentId),
            Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero),
            PlatformCommissionReversalAmount = decimal.Round(platformCommissionReversalAmount, 2, MidpointRounding.AwayFromZero),
            Currency = currency.Trim().ToUpperInvariant(),
            IdempotencyKey = idempotencyKey.Trim(),
            ProviderTransactionId = string.IsNullOrWhiteSpace(providerTransactionId)
                ? null
                : providerTransactionId.Trim(),
            Status = PaymentRefundStatus.Pending,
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
        Status = PaymentRefundStatus.Succeeded;
        CompletedAtUtc = nowUtc;
    }

    public void MarkFailed(string? errorCode, DateTime nowUtc)
    {
        EnsurePending();
        EnsureUtc(nowUtc);
        ErrorCode = string.IsNullOrWhiteSpace(errorCode) ? "ProviderRefundFailed" : errorCode.Trim();
        Status = PaymentRefundStatus.Failed;
        CompletedAtUtc = nowUtc;
    }

    private void EnsurePending()
    {
        if (Status != PaymentRefundStatus.Pending)
            throw new InvalidOperationException("Only pending refunds can be completed.");
    }

    private static void EnsureUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Timestamp must be UTC.", nameof(value));
    }
}
