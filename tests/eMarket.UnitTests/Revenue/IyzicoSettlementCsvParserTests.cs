using eMarket.Application.Reports.SettlementReconciliation;

namespace eMarket.UnitTests.Revenue;

public sealed class IyzicoSettlementCsvParserTests
{
    [Fact]
    public void Parse_MapsTransactionRowsAndSeparateSettlementSummary()
    {
        var csv = """
            transactionDate,transactionType,paymentTxId,paymentId,conversationId,refundConversationId,price,paidPrice,transactionCurrency,iyziCommissionFee,merchantPayoutAmount,settlementReferenceCode,settlementResolveDate
            2026-12-18T10:00:00Z,postauth,tx-100,pay-100,11111111-1111-1111-1111-111111111111,,100.00,100.00,TRY,2.00,95.00,settle-100,2026-12-19T10:00:00Z
            transactionCurrency,totalMerchantPayoutAmount,netAmount,bankName,bankReferenceCode
            TRY,95.00,95.00,Example Bank,bank-ref-100
            """;

        var result = IyzicoSettlementCsvParser.Parse(csv);

        var row = Assert.Single(result.Rows);
        Assert.Equal("TX-100", row.PaymentTransactionId?.ToUpperInvariant());
        Assert.Equal("POSTAUTH", row.TransactionType);
        Assert.Equal(100m, row.PaidPrice);
        Assert.Equal(95m, row.SettlementAmount);
        Assert.Equal("TRY", row.Currency);

        Assert.NotNull(result.Summary);
        Assert.Equal(95m, result.Summary.TotalMerchantPayoutAmount);
        Assert.Equal("bank-ref-100", result.Summary.BankReferenceCode);
        Assert.Equal("TRY", result.Summary.Currency);
    }

    [Fact]
    public void Parse_SupportsQuotedCommas()
    {
        var csv = string.Join(Environment.NewLine, new[]
        {
            "transactionDate,transactionType,paymentTxId,paymentId,conversationId,price,paidPrice,transactionCurrency,buyerName",
            "2026-12-18,refund,tx-200,pay-200,22222222-2222-2222-2222-222222222222,10.00,10.00,TRY,\\"Smith, A\\""
        });

        var result = IyzicoSettlementCsvParser.Parse(csv);

        Assert.Single(result.Rows);
        Assert.Equal("REFUND", result.Rows[0].TransactionType);
    }

    [Fact]
    public void Parse_RejectsUnterminatedQuotedField()
    {
        var csv = """
            transactionDate,transactionType,paymentTxId,paymentId,conversationId,price,paidPrice,transactionCurrency
            2026-12-18,refund,tx-200,pay-200,22222222-2222-2222-2222-222222222222,10.00,10.00,TRY,"unfinished
            """;

        Assert.Throws<FormatException>(() => IyzicoSettlementCsvParser.Parse(csv));
    }
}
