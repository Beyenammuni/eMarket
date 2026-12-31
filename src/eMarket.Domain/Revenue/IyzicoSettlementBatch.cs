namespace eMarket.Domain.Revenue;

public sealed class IyzicoSettlementBatch
{
    private IyzicoSettlementBatch() { }

    public Guid Id { get; private set; }
    public string FileName { get; private set; } = string.Empty;
    public string FileSha256 { get; private set; } = string.Empty;
    public string Currency { get; private set; } = string.Empty;
    public decimal? NetAmount { get; private set; }
    public decimal? TotalMerchantPayoutAmount { get; private set; }
    public string? SettlementReferenceCode { get; private set; }
    public string? BankReferenceCode { get; private set; }
    public string? BankName { get; private set; }
    public DateTime? SettlementDateUtc { get; private set; }
    public int RowCount { get; private set; }
    public int MatchedCount { get; private set; }
    public int UnmatchedCount { get; private set; }
    public int DiscrepancyCount { get; private set; }
    public string ProviderReconciliationStatus { get; private set; } = "Pending";
    public string BankReconciliationStatus { get; private set; } = "PendingBankStatement";
    public string? BankStatementReference { get; private set; }
    public decimal? BankStatementAmount { get; private set; }
    public string? BankStatementCurrency { get; private set; }
    public DateTime? BankStatementDateUtc { get; private set; }
    public Guid ImportedByUserId { get; private set; }
    public DateTime ImportedAtUtc { get; private set; }

    public static IyzicoSettlementBatch Create(
        string fileName,
        string fileSha256,
        string currency,
        decimal? netAmount,
        decimal? totalMerchantPayoutAmount,
        string? settlementReferenceCode,
        string? bankReferenceCode,
        string? bankName,
        DateTime? settlementDateUtc,
        Guid importedByUserId,
        DateTime importedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Trim().Length > 255)
            throw new ArgumentException("A file name of at most 255 characters is required.", nameof(fileName));
        if (string.IsNullOrWhiteSpace(fileSha256) || fileSha256.Trim().Length != 64)
            throw new ArgumentException("A SHA-256 file hash is required.", nameof(fileSha256));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new ArgumentException("A three-letter currency is required.", nameof(currency));
        if (netAmount < 0 || totalMerchantPayoutAmount < 0)
            throw new ArgumentOutOfRangeException(nameof(netAmount));
        if (importedByUserId == Guid.Empty)
            throw new ArgumentException("Importing administrator is required.", nameof(importedByUserId));
        EnsureUtc(importedAtUtc);
        if (settlementDateUtc.HasValue) EnsureUtc(settlementDateUtc.Value);

        return new IyzicoSettlementBatch
        {
            Id = Guid.NewGuid(),
            FileName = fileName.Trim(),
            FileSha256 = fileSha256.Trim().ToUpperInvariant(),
            Currency = currency.Trim().ToUpperInvariant(),
            NetAmount = netAmount,
            TotalMerchantPayoutAmount = totalMerchantPayoutAmount,
            SettlementReferenceCode = Normalize(settlementReferenceCode),
            BankReferenceCode = Normalize(bankReferenceCode),
            BankName = Normalize(bankName),
            SettlementDateUtc = settlementDateUtc,
            ImportedByUserId = importedByUserId,
            ImportedAtUtc = importedAtUtc
        };
    }

    public void SetReconciliationCounts(int rowCount, int matched, int unmatched, int discrepancies)
    {
        if (rowCount < 0 || matched < 0 || unmatched < 0 || discrepancies < 0 ||
            matched + unmatched + discrepancies != rowCount)
            throw new ArgumentOutOfRangeException(nameof(rowCount));

        RowCount = rowCount;
        MatchedCount = matched;
        UnmatchedCount = unmatched;
        DiscrepancyCount = discrepancies;
        ProviderReconciliationStatus = discrepancies > 0
            ? "Discrepancy"
            : unmatched > 0
                ? "PartiallyMatched"
                : "Matched";
    }

    // Old "Matched" lines do not count as verified financial evidence.
    public bool IsFinanciallyReconciled(int verifiedLines) =>
        RowCount > 0 && MatchedCount == RowCount && verifiedLines == RowCount &&
        ProviderReconciliationStatus == "Matched";

    public bool IsFinalSettlementCompleted(int verifiedLines) =>
        IsFinanciallyReconciled(verifiedLines) && BankReconciliationStatus == "Matched" &&
        BankStatementDateUtc.HasValue && !string.IsNullOrWhiteSpace(BankReferenceCode) &&
        string.Equals(BankReferenceCode, BankStatementReference, StringComparison.OrdinalIgnoreCase) &&
        BankStatementCurrency == Currency && BankStatementAmount.HasValue &&
        BankStatementAmount == (TotalMerchantPayoutAmount ?? NetAmount);

    public void RecordBankStatementMatch(
        string bankReference,
        decimal amount,
        string currency,
        DateTime statementDateUtc)
    {
        if (string.IsNullOrWhiteSpace(BankReferenceCode))
            throw new InvalidOperationException("The iyzico settlement report has no bank reference code; automatic bank matching is not possible.");
        if (string.IsNullOrWhiteSpace(bankReference))
            throw new ArgumentException("Bank statement reference is required.", nameof(bankReference));
        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
            throw new ArgumentException("A three-letter currency is required.", nameof(currency));
        if (amount < 0)
            throw new ArgumentOutOfRangeException(nameof(amount));
        EnsureUtc(statementDateUtc);

        BankStatementReference = bankReference.Trim();
        BankStatementAmount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
        BankStatementCurrency = currency.Trim().ToUpperInvariant();
        BankStatementDateUtc = statementDateUtc;

        var expectedAmount = TotalMerchantPayoutAmount ?? NetAmount;
        if (!expectedAmount.HasValue)
        {
            BankReconciliationStatus = "NeedsReview";
            return;
        }

        var referenceMatches = string.Equals(
            BankReferenceCode.Trim(),
            bankReference.Trim(),
            StringComparison.OrdinalIgnoreCase);
        var currencyMatches = string.Equals(
            Currency,
            BankStatementCurrency,
            StringComparison.OrdinalIgnoreCase);
        var amountMatches = decimal.Round(expectedAmount.Value, 2, MidpointRounding.AwayFromZero) ==
                            BankStatementAmount.Value;

        BankReconciliationStatus = referenceMatches && currencyMatches && amountMatches
            ? "Matched"
            : "Discrepancy";
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void EnsureUtc(DateTime value)
    {
        if (value.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Timestamp must be UTC.");
    }
}
