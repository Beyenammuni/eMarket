namespace eMarket.Domain.Revenue;

public sealed class IyzicoSettlementLine
{
    private IyzicoSettlementLine() { }

    public Guid Id { get; private set; }
    public Guid BatchId { get; private set; }
    public int RowNumber { get; private set; }
    public DateTime? TransactionDateUtc { get; private set; }
    public string TransactionType { get; private set; } = string.Empty;
    public string? TransactionStatus { get; private set; }
    public string? PaymentTransactionId { get; private set; }
    public string? ProviderPaymentId { get; private set; }
    public string? ConversationId { get; private set; }
    public string Currency { get; private set; } = string.Empty;
    public decimal? Price { get; private set; }
    public decimal? PaidPrice { get; private set; }
    public decimal? IyzicoCommissionFee { get; private set; }
    public decimal? SettlementAmount { get; private set; }
    public decimal? SubMerchantPayout { get; private set; }
    public string? SettlementReferenceCode { get; private set; }
    public DateTime? SettlementDateUtc { get; private set; }
    public string MatchStatus { get; private set; } = "Unmatched";
    public Guid? MatchedPaymentId { get; private set; }
    public Guid? MatchedSellerPlanPaymentId { get; private set; }
    public Guid? MatchedRefundId { get; private set; }
    public decimal? ExpectedAmount { get; private set; }
    public decimal? DifferenceAmount { get; private set; }
    public string? MatchNote { get; private set; }

    public bool ProviderMatched => MatchStatus is "ProviderMatched" or "FinanciallyReconciled";
    public bool FinanciallyReconciled => MatchStatus == "FinanciallyReconciled";

    // Length-delimited evidence in the existing nvarchar(500) preserves both conversation IDs.
    // Legacy free-text notes carry no refund evidence.
    private const string RefundPrefix = "refund/v1/";
    public string? RefundConversationId
    {
        get
        {
            if (MatchNote is null || !MatchNote.StartsWith(RefundPrefix, StringComparison.Ordinal)) return null;
            var rest = MatchNote.AsSpan(RefundPrefix.Length);
            var end = rest.IndexOf(':');
            return end > 0 && int.TryParse(rest[..end], out var length) && length is > 0 and <= 120 &&
                rest.Length > end + length ? rest.Slice(end + 1, length).ToString() : null;
        }
    }

    public static IyzicoSettlementLine Create(
        Guid batchId,
        int rowNumber,
        DateTime? transactionDateUtc,
        string transactionType,
        string? transactionStatus,
        string? paymentTransactionId,
        string? providerPaymentId,
        string? conversationId,
        string currency,
        decimal? price,
        decimal? paidPrice,
        decimal? iyzicoCommissionFee,
        decimal? settlementAmount,
        decimal? subMerchantPayout,
        string? settlementReferenceCode,
        DateTime? settlementDateUtc,
        string matchStatus,
        Guid? matchedPaymentId,
        Guid? matchedSellerPlanPaymentId,
        Guid? matchedRefundId,
        decimal? expectedAmount,
        string? matchNote,
        string? refundConversationId = null)
    {
        if (batchId == Guid.Empty) throw new ArgumentException("Settlement batch is required.", nameof(batchId));
        if (rowNumber <= 0) throw new ArgumentOutOfRangeException(nameof(rowNumber));
        if (string.IsNullOrWhiteSpace(transactionType)) throw new ArgumentException("Transaction type is required.", nameof(transactionType));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3) throw new ArgumentException("A three-letter currency is required.", nameof(currency));
        if (price < 0 || paidPrice < 0 || iyzicoCommissionFee < 0 || settlementAmount < 0 || subMerchantPayout < 0)
            throw new ArgumentOutOfRangeException(nameof(price));
        if (transactionDateUtc.HasValue && transactionDateUtc.Value.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Transaction date must be UTC.", nameof(transactionDateUtc));
        if (settlementDateUtc.HasValue && settlementDateUtc.Value.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Settlement date must be UTC.", nameof(settlementDateUtc));

        if (Normalize(refundConversationId) is { } reference)
        {
            matchNote = $"{RefundPrefix}{reference.Length}:{reference} {matchNote}";
            if (reference.Length > 120 || matchNote.Length > 500)
                throw new ArgumentException("Refund evidence exceeds storage limits.", nameof(refundConversationId));
        }

        var actual = paidPrice ?? price;
        var difference = expectedAmount.HasValue && actual.HasValue
            ? decimal.Round(actual.Value - expectedAmount.Value, 2, MidpointRounding.AwayFromZero)
            : (decimal?)null;

        return new IyzicoSettlementLine
        {
            Id = Guid.NewGuid(),
            BatchId = batchId,
            RowNumber = rowNumber,
            TransactionDateUtc = transactionDateUtc,
            TransactionType = transactionType.Trim().ToUpperInvariant(),
            TransactionStatus = Normalize(transactionStatus),
            PaymentTransactionId = Normalize(paymentTransactionId),
            ProviderPaymentId = Normalize(providerPaymentId),
            ConversationId = Normalize(conversationId),
            Currency = currency.Trim().ToUpperInvariant(),
            Price = price,
            PaidPrice = paidPrice,
            IyzicoCommissionFee = iyzicoCommissionFee,
            SettlementAmount = settlementAmount,
            SubMerchantPayout = subMerchantPayout,
            SettlementReferenceCode = Normalize(settlementReferenceCode),
            SettlementDateUtc = settlementDateUtc,
            MatchStatus = matchStatus,
            MatchedPaymentId = matchedPaymentId,
            MatchedSellerPlanPaymentId = matchedSellerPlanPaymentId,
            MatchedRefundId = matchedRefundId,
            ExpectedAmount = expectedAmount,
            DifferenceAmount = difference,
            MatchNote = Normalize(matchNote)
        };
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
