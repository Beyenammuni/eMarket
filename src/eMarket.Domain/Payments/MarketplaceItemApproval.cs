namespace eMarket.Domain.Payments;

public enum MarketplaceItemApprovalStatus
{
    Pending = 1,
    Processing = 2,
    Succeeded = 3,
    Failed = 4,
    Unknown = 5
}

/// <summary>
/// Durable idempotency record for one iyzico Marketplace payment transaction.
/// Processing and Unknown records are deliberately never retried automatically:
/// the remote operation may already have succeeded.
/// </summary>
public sealed class MarketplaceItemApproval
{
    private MarketplaceItemApproval() { }

    public Guid Id { get; private set; }
    public PaymentId PaymentId { get; private set; } = default!;
    public string ItemId { get; private set; } = string.Empty;
    public string PaymentTransactionId { get; private set; } = string.Empty;
    public string ConversationId { get; private set; } = string.Empty;
    public MarketplaceItemApprovalStatus Status { get; private set; }
    public int AttemptCount { get; private set; }
    public string? LastError { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime UpdatedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }
    public DateTime? ReconciledAtUtc { get; private set; }
    public Guid? ReconciledByUserId { get; private set; }
    public string? ReconciliationReference { get; private set; }
    public string? ReconciliationNote { get; private set; }

    public static MarketplaceItemApproval CreatePending(
        Guid paymentId,
        string itemId,
        string paymentTransactionId,
        string conversationId,
        DateTime nowUtc)
    {
        if (paymentId == Guid.Empty) throw new ArgumentException("Payment ID is required.", nameof(paymentId));
        if (string.IsNullOrWhiteSpace(itemId)) throw new ArgumentException("Item ID is required.", nameof(itemId));
        if (string.IsNullOrWhiteSpace(paymentTransactionId)) throw new ArgumentException("Payment transaction ID is required.", nameof(paymentTransactionId));
        if (string.IsNullOrWhiteSpace(conversationId)) throw new ArgumentException("Conversation ID is required.", nameof(conversationId));
        EnsureUtc(nowUtc);

        return new MarketplaceItemApproval
        {
            Id = Guid.NewGuid(),
            PaymentId = PaymentId.Create(paymentId),
            ItemId = itemId.Trim(),
            PaymentTransactionId = paymentTransactionId.Trim(),
            ConversationId = conversationId.Trim(),
            Status = MarketplaceItemApprovalStatus.Pending,
            CreatedAtUtc = nowUtc,
            UpdatedAtUtc = nowUtc
        };
    }

    public bool TryStart(DateTime nowUtc)
    {
        EnsureUtc(nowUtc);
        if (Status != MarketplaceItemApprovalStatus.Pending)
            return false;

        Status = MarketplaceItemApprovalStatus.Processing;
        AttemptCount++;
        UpdatedAtUtc = nowUtc;
        LastError = null;
        return true;
    }

    public void MarkSucceeded(DateTime nowUtc)
    {
        EnsureProcessing();
        EnsureUtc(nowUtc);
        Status = MarketplaceItemApprovalStatus.Succeeded;
        UpdatedAtUtc = nowUtc;
        CompletedAtUtc = nowUtc;
        LastError = null;
    }

    public void MarkFailed(string? error, DateTime nowUtc)
    {
        EnsureProcessing();
        EnsureUtc(nowUtc);
        Status = MarketplaceItemApprovalStatus.Failed;
        UpdatedAtUtc = nowUtc;
        CompletedAtUtc = nowUtc;
        LastError = NormalizeError(error);
    }

    public void MarkUnknown(string? error, DateTime nowUtc)
    {
        EnsureProcessing();
        EnsureUtc(nowUtc);
        Status = MarketplaceItemApprovalStatus.Unknown;
        UpdatedAtUtc = nowUtc;
        LastError = NormalizeError(error);
    }

    public void ResolveUnknownFromProviderEvidence(
        bool providerConfirmedApproved,
        string providerReference,
        string note,
        Guid administratorUserId,
        DateTime nowUtc)
    {
        if (Status != MarketplaceItemApprovalStatus.Unknown)
            throw new InvalidOperationException("Only an unknown approval can be reconciled.");
        if (string.IsNullOrWhiteSpace(providerReference))
            throw new ArgumentException("Provider evidence reference is required.", nameof(providerReference));
        if (string.IsNullOrWhiteSpace(note))
            throw new ArgumentException("A reconciliation note is required.", nameof(note));
        if (administratorUserId == Guid.Empty)
            throw new ArgumentException("Administrator user ID is required.", nameof(administratorUserId));
        EnsureUtc(nowUtc);

        Status = providerConfirmedApproved
            ? MarketplaceItemApprovalStatus.Succeeded
            : MarketplaceItemApprovalStatus.Failed;
        UpdatedAtUtc = nowUtc;
        CompletedAtUtc = nowUtc;
        ReconciledAtUtc = nowUtc;
        ReconciledByUserId = administratorUserId;
        ReconciliationReference = providerReference.Trim()[..Math.Min(providerReference.Trim().Length, 200)];
        ReconciliationNote = note.Trim()[..Math.Min(note.Trim().Length, 1000)];
        LastError = providerConfirmedApproved
            ? null
            : "Provider evidence confirmed that the item was not approved. Automatic retry remains disabled.";
    }

    private void EnsureProcessing()
    {
        if (Status != MarketplaceItemApprovalStatus.Processing)
            throw new InvalidOperationException("Only a processing approval can be completed.");
    }

    private static string NormalizeError(string? error)
        => string.IsNullOrWhiteSpace(error) ? "ProviderResultUnknown" : error.Trim()[..Math.Min(error.Trim().Length, 500)];

    private static void EnsureUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Timestamp must be UTC.", nameof(value));
    }
}
