using System.Text;
using eMarket.Api.Endpoints.Admin;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Payments;
using eMarket.Domain.Revenue;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace eMarket.IntegrationTests;

public sealed partial class RefundEndpointTests
{
    private readonly List<IyzicoSettlementBatch> batches = [];
    private readonly List<IyzicoSettlementLine> lines = [];

    private async Task Import(string row, int expected = 201)
    {
        db.SetupGet(x => x.SellerPlanPayments).Returns(Set<SellerPlanPayment>([]));
        db.SetupGet(x => x.SellerPlanRefunds).Returns(Set<SellerPlanRefund>([]));
        db.SetupGet(x => x.IyzicoSettlementBatches).Returns(Set(batches));
        var set = Set(lines);
        Mock.Get(set).Setup(x => x.AddRange(It.IsAny<IEnumerable<IyzicoSettlementLine>>()))
            .Callback<IEnumerable<IyzicoSettlementLine>>(lines.AddRange);
        db.SetupGet(x => x.IyzicoSettlementLines).Returns(set);
        var csv = "transactionType,paymentTxId,paymentId,conversationId,refundConversationId,price,paidPrice,currency,transactionStatus\n" + row;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(csv));
        var file = new FormFile(stream, 0, stream.Length, "file", "settlement.csv");
        var before = (payments.Count, orders.Count, refunds.Count, ledger.Count, sent.Count);
        var result = await IyzicoSettlementReconciliationEndpoints.ImportAsync(file, admin.Object, db.Object, default);
        Assert.Equal(expected, ((IStatusCodeHttpResult)result).StatusCode);
        Assert.Equal(before, (payments.Count, orders.Count, refunds.Count, ledger.Count, sent.Count));
    }

    [Theory]
    [InlineData(PaymentStatus.Succeeded, true, "FinanciallyReconciled")]
    [InlineData(PaymentStatus.Succeeded, false, "ProviderMatched")]
    [InlineData(PaymentStatus.Pending, true, "ProviderMatched")]
    [InlineData(PaymentStatus.Failed, true, "ProviderMatched")]
    [InlineData(PaymentStatus.Cancelled, true, "ProviderMatched")]
    public async Task SettlementChecksSuccessAndRecognition(PaymentStatus status, bool recognition, string expected)
    {
        var p = Pay();
        typeof(Payment).GetProperty(nameof(Payment.Status))!.SetValue(p, status);
        if (!recognition) ledger.Clear();
        var row = $"PAYMENT,tx0,provider,{p.Id.Value},,99.99,99.99,TRY,SUCCESS";
        await Import(row);
        await Import(row, 200);
        var batch = Assert.Single(batches);
        Assert.Equal(expected, Assert.Single(lines).MatchStatus);
        Assert.Equal(status, p.Status);
        Assert.Equal(1, batch.MatchedCount);
        Assert.False(batch.IsFinalSettlementCompleted(lines.Count(x => x.FinanciallyReconciled)));
    }

    [Theory]
    [InlineData("USD", "99.99", "provider")]
    [InlineData("TRY", "99.98", "provider")]
    [InlineData("TRY", "99.99", "other")]
    public async Task SettlementDiscrepancies(string currency, string price, string provider)
    {
        var p = Pay();
        await Import($"POSTAUTH,tx0,{provider},{p.Id.Value},,{price},99.99,{currency},SUCCESS");
        Assert.Equal("Discrepancy", Assert.Single(lines).MatchStatus);
        Assert.Equal(1, Assert.Single(batches).DiscrepancyCount);
    }

    [Theory]
    [InlineData("ok", "FinanciallyReconciled")]
    [InlineData("missing", "ProviderMatched")]
    [InlineData("wrongRefund", "ProviderMatched")]
    [InlineData("wrongOriginal", "ProviderMatched")]
    [InlineData("pending", "ProviderMatched")]
    [InlineData("failed", "ProviderMatched")]
    public async Task SettlementRefundEvidence(string scenario, string expected)
    {
        var payment = Pay();
        var key = Guid.NewGuid();
        if (scenario == "pending") outcome = new(false, true, null, "unknown");
        if (scenario == "failed") outcome = new(false, false, null, "failed");
        await Refund(10m, key: key.ToString("N"));
        var refund = Assert.Single(refunds);
        var status = refund.Status;
        if (scenario == "missing") ledger.Remove(Assert.Single(Reversals));
        if (scenario is "wrongRefund" or "wrongOriginal")
            typeof(PlatformRevenueLedgerEntry).GetProperty(scenario == "wrongRefund" ? "PaymentRefundId" : "OriginalEntryId")!
                .SetValue(Assert.Single(Reversals), Guid.NewGuid());
        var row = $"REFUND,tx0,provider,{payment.Id.Value},{key:D},10,10,TRY,SUCCESS";
        await Import(row);
        await Import(row, 200);
        var line = Assert.Single(lines);
        Assert.Equal(expected, line.MatchStatus);
        Assert.Equal(refund.Id, line.MatchedRefundId);
        Assert.Equal(payment.Id.Value.ToString(), line.ConversationId);
        Assert.Equal(key.ToString("D"), line.RefundConversationId);
        using var context = new eMarket.Infrastructure.Persistence.AppDbContext(
            new DbContextOptionsBuilder<eMarket.Infrastructure.Persistence.AppDbContext>().UseSqlServer().Options);
        var restored = (IyzicoSettlementLine)context.Entry(line).CurrentValues.ToObject();
        Assert.Equal(key.ToString("D"), restored.RefundConversationId);
        Assert.Equal(payment.Id.Value.ToString(), restored.ConversationId);
        Assert.Equal(refund.Id, restored.MatchedRefundId);
        Assert.Equal(refund.IdempotencyKey, Guid.Parse(line.RefundConversationId!).ToString("N"));
        Assert.Equal(status, refund.Status);
        Assert.Single(sent);
    }

    [Fact]
    public async Task SettlementRejectsUnexpectedRecognitionEvenWithDifferentKey()
    {
        var payment = Pay();
        var entry = Assert.Single(ledger);
        ledger.Add(PlatformRevenueLedgerEntry.Recognize(entry.Category, entry.SourceType, entry.SourceId,
            entry.BusinessId, entry.GrossTransactionAmount, entry.PlatformRevenueAmount, entry.Currency,
            "second-key", entry.Provider, entry.ProviderReference, DateTime.UtcNow));
        await Import($"PAYMENT,tx0,provider,{payment.Id.Value},,99.99,99.99,TRY,SUCCESS");
        Assert.Equal("ProviderMatched", Assert.Single(lines).MatchStatus);
    }

    [Fact]
    public async Task SettlementRejectsDuplicateTransactionsWithinReport()
    {
        var p = Pay();
        var row = $"PAYMENT,tx0,provider,{p.Id.Value},,99.99,99.99,TRY,SUCCESS";
        await Import(row + "\n" + row);
        Assert.Equal(2, lines.Count);
        Assert.All(lines, line => Assert.Equal("ReviewRequired", line.MatchStatus));
    }

    [Fact]
    public async Task SettlementB2BRequiresBothBankAndFinancialEvidence()
    {
        PaySupplier();
        await Import($"PAYMENT,,supplier-payment,{payments[0].Id.Value},,99.99,99.99,TRY,SUCCESS\n" +
            "transactionCurrency,totalMerchantPayoutAmount,netAmount,bankName,bankReferenceCode\nTRY,95,95,Bank,bank1");
        var batch = Assert.Single(batches);
        Assert.True(Assert.Single(lines).FinanciallyReconciled);
        Assert.False(batch.IsFinalSettlementCompleted(1));
        batch.RecordBankStatementMatch("bank1", 94m, "TRY", DateTime.UtcNow);
        Assert.False(batch.IsFinalSettlementCompleted(1));
        batch.RecordBankStatementMatch("bank1", 95m, "TRY", DateTime.UtcNow);
        Assert.False(batch.IsFinalSettlementCompleted(0));
        Assert.True(batch.IsFinalSettlementCompleted(1));
    }

    [Fact]
    public async Task SettlementKeepsRefundOnlyReference()
    {
        Pay();
        var key = Guid.NewGuid().ToString("N");
        await Refund(10m, key: key);
        await Import($"REFUND,,,,{key},10,10,TRY,SUCCESS");
        Assert.Equal(key, Assert.Single(lines).RefundConversationId);
        Assert.True(lines[0].FinanciallyReconciled);
    }
}

public sealed partial class BackendSqlTests
{
    [Fact]
    public async Task SettlementRefundEvidenceSurvivesReload()
    {
        await using var db = database.Open();
        var batch = IyzicoSettlementBatch.Create("test.csv", new string('A', 64), "TRY", null, null,
            null, null, null, null, Guid.NewGuid(), DateTime.UtcNow);
        var key = Guid.NewGuid().ToString("D");
        var payment = Guid.NewGuid();
        var line = IyzicoSettlementLine.Create(batch.Id, 2, null, "REFUND", "SUCCESS", "tx", "provider",
            payment.ToString(), "TRY", 10m, 10m, null, null, null, null, null, "ProviderMatched",
            payment, null, Guid.NewGuid(), 10m, "Pending", key);
        db.AddRange(batch, line);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var saved = await db.IyzicoSettlementLines.SingleAsync(x => x.Id == line.Id);
        Assert.Equal(key, saved.RefundConversationId);
        Assert.Equal(payment.ToString(), saved.ConversationId);
        Assert.Equal(line.MatchedRefundId, saved.MatchedRefundId);
        Assert.False(saved.FinanciallyReconciled);
    }
}
