using eMarket.Domain.Revenue;

namespace eMarket.UnitTests.Revenue;

public sealed class IyzicoSettlementBatchTests
{
    private static readonly DateTime Now =
        new(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void SetReconciliationCounts_ComputesMatchedStatus()
    {
        var batch = CreateBatch();

        batch.SetReconciliationCounts(3, 3, 0, 0);

        Assert.Equal("Matched", batch.ProviderReconciliationStatus);
        Assert.Equal(3, batch.RowCount);
        Assert.Equal(3, batch.MatchedCount);
    }

    [Fact]
    public void SetReconciliationCounts_ReportsPartialAndDiscrepancy()
    {
        var partial = CreateBatch();
        partial.SetReconciliationCounts(3, 2, 1, 0);
        Assert.Equal("PartiallyMatched", partial.ProviderReconciliationStatus);

        var discrepancy = CreateBatch();
        discrepancy.SetReconciliationCounts(3, 1, 1, 1);
        Assert.Equal("Discrepancy", discrepancy.ProviderReconciliationStatus);
    }

    [Fact]
    public void RecordBankStatementMatch_RequiresExactReferenceCurrencyAndAmount()
    {
        var batch = CreateBatch();
        batch.RecordBankStatementMatch("bank-ref-1", 95m, "TRY", Now.AddDays(1));

        Assert.Equal("Matched", batch.BankReconciliationStatus);
        Assert.Equal(95m, batch.BankStatementAmount);
    }

    [Fact]
    public void RecordBankStatementMatch_RecordsDiscrepancyWhenAmountDiffers()
    {
        var batch = CreateBatch();
        batch.RecordBankStatementMatch("bank-ref-1", 94.99m, "TRY", Now.AddDays(1));

        Assert.Equal("Discrepancy", batch.BankReconciliationStatus);
    }

    private static IyzicoSettlementBatch CreateBatch() =>
        IyzicoSettlementBatch.Create(
            "settlement.csv",
            new string('A', 64),
            "TRY",
            95m,
            95m,
            "settlement-ref-1",
            "bank-ref-1",
            "Example Bank",
            Now,
            Guid.NewGuid(),
            Now);
}
