using System.Linq.Expressions;
using eMarket.Api.Endpoints.Admin;
using eMarket.Application.Common.Interfaces;
using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Businesses.ValueObjects;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Identity;
using eMarket.Domain.Payments;
using eMarket.Domain.Procurement;
using eMarket.Domain.Revenue;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders.ValueObjects;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;
using Moq;

namespace eMarket.IntegrationTests;

// Invoke the mapped POST handlers with real domain objects and a recording provider.
// The list-backed DbSets deliberately do not model SQL locks or transaction rollback.
public sealed partial class RefundEndpointTests
{
    private readonly Mock<IBusinessDbContext> db = new();
    private readonly Mock<ICurrentUser> admin = new();
    private readonly Mock<IPaymentGateway> gateway = new(MockBehavior.Strict);
    private readonly List<Payment> payments = [];
    private readonly List<Order> orders = [];
    private readonly List<SupplierPurchaseOrder> purchases = [];
    private readonly List<PaymentRefund> refunds = [];
    private readonly List<PlatformRevenueLedgerEntry> ledger = [];
    private readonly List<(string Reference, decimal Amount, string? Currency, string Key)> sent = [];
    private readonly UserId customer = UserId.New();
    private readonly Guid checkout = Guid.NewGuid();
    private PaymentRefundGatewayResult outcome = new(true, false, "refunded", null);
    private IEnumerable<PlatformRevenueLedgerEntry> Reversals => ledger.Where(x => x.Kind == PlatformRevenueEntryKind.Reversal);

    public RefundEndpointTests()
    {
        admin.SetupGet(x => x.UserId).Returns(UserId.New());
        admin.SetupGet(x => x.IsAuthenticated).Returns(true);
        admin.Setup(x => x.IsInRole("Admin")).Returns(true);
        db.SetupGet(x => x.Payments).Returns(Set(payments));
        db.SetupGet(x => x.Orders).Returns(Set(orders));
        db.SetupGet(x => x.SupplierPurchaseOrders).Returns(Set(purchases));
        db.SetupGet(x => x.PaymentRefunds).Returns(Set(refunds));
        db.SetupGet(x => x.PlatformRevenueLedgerEntries).Returns(Set(ledger));
        db.Setup(x => x.ExecuteInSerializableTransactionAsync(
                It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task> run, CancellationToken ct) => run(ct));
        gateway.Setup(x => x.RefundPaymentTransactionAsync(It.IsAny<string>(), It.IsAny<decimal>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, decimal amount, string currency, string key, string _, CancellationToken _) =>
                Record(id, amount, currency, key));
        gateway.Setup(x => x.RefundPaymentAsync(It.IsAny<string>(), It.IsAny<decimal>(),
                It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns((string id, decimal amount, string key, string _, CancellationToken _) =>
                Record(id, amount, null, key));
    }

    private Task<PaymentRefundGatewayResult> Record(string reference, decimal amount, string? currency, string key)
    {
        Assert.Contains(refunds, r => r.IdempotencyKey == key && r.Status == PaymentRefundStatus.Pending);
        sent.Add((reference, amount, currency, key));
        return Task.FromResult(outcome);
    }

    private Order AddOrder(BusinessId shop, params decimal[] prices)
    {
        var address = DeliveryAddress.Create("Test Customer", "+12025550101", "Test Street 10",
            "Test City", "Test District", "63000", "Test Neighborhood", "Test Street", "10", "2", null, null);
        var order = Order.Create(customer, shop, BranchId.New(), address.Value!, 0m, checkout).Value!;
        foreach (var price in prices) AddItem(order, ProductId.New(), price);
        orders.Add(order);
        return order;
    }

    private static void AddItem(Order order, ProductId product, decimal price)
    {
        var money = Money.Create(price, Currency.TRY);
        Assert.True(order.AddItem(product, "Test product", money, Money.Zero(Currency.TRY), money, 1).IsSuccess);
    }

    private Payment Pay(bool snapshot = true, string ledgerCurrency = "TRY", decimal rate = 10m)
    {
        if (orders.Count == 0) AddOrder(BusinessId.New(), 99.99m);
        var lines = orders.SelectMany(o => o.Items.Select(i => CommissionSnapshotLine.Create(o.Id.Value,
            o.BusinessId.Value, i.Id, i.ProductId.Value, i.UnitPrice.Amount, rate, Currency.TRY))).ToArray();
        var gross = lines.Sum(x => x.GrossAmount);
        var payment = Payment.Create(orders[0].Id.Value, Money.Create(gross, Currency.TRY),
            PaymentMethod.Card, lines.Sum(x => x.CommissionAmount) / gross * 100m).Value!;
        if (snapshot) Assert.True(payment.SetCommissionSnapshot(lines).IsSuccess);
        Assert.True(payment.SetProviderTransactions(lines.Select((l, n) => new PaymentTransactionReference(
            l.ProviderBasketItemId.ToString(), $"tx{n}", l.GrossAmount, l.GrossAmount)).ToArray()).IsSuccess);
        Assert.True(payment.MarkAsSucceeded("iyzico", "provider").IsSuccess);
        payments.Add(payment);
        foreach (var order in orders)
        {
            Assert.True(order.MarkAsPaid().IsSuccess);
            var commission = lines.Where(l => l.OrderId == order.Id.Value).Sum(l => l.CommissionAmount);
            if (commission > 0)
                ledger.Add(PlatformRevenueLedgerEntry.Recognize(PlatformRevenueCategory.B2CMarketplaceCommission,
                    "Payment", payment.Id.Value, order.BusinessId.Value, order.TotalAmount, commission, ledgerCurrency,
                    $"B2C:PAYMENT:{payment.Id.Value:N}:ORDER:{order.Id.Value:N}", "iyzico", "provider", DateTime.UtcNow));
        }
        return payment;
    }

    private SupplierPurchaseOrder PaySupplier(decimal price = 99.99m)
    {
        var now = DateTime.UtcNow;
        var order = SupplierPurchaseOrder.Submit(BusinessId.New(), BranchId.New(), BusinessId.New(),
            Guid.NewGuid(), Guid.NewGuid(), ProductId.New(), 1, price, "TRY", 10m, now);
        order.Accept(now);
        order.RecordReceipt(1, now);
        var payment = Payment.CreateForPurchaseOrder(order, PaymentMethod.Card).Value!;
        Assert.True(payment.MarkAsSucceeded("iyzico", "supplier-payment").IsSuccess);
        order.ConfirmPayment(now);
        purchases.Add(order);
        payments.Add(payment);
        ledger.Add(PlatformRevenueLedgerEntry.Recognize(PlatformRevenueCategory.B2BSupplierCommission,
            "SupplierPurchaseOrder", order.Id, order.SupplierBusinessId.Value, order.ReceivedAmount,
            order.PlatformCommissionAmount, order.Currency, $"B2B:SUPPLIER-PO:{order.Id:N}",
            "iyzico", "supplier-payment", now));
        return order;
    }

    private async Task<int?> Refund(decimal amount, string tx = "tx0", string? key = null)
    {
        key ??= Guid.NewGuid().ToString("N");
        var result = purchases.Count == 0
            ? await B2CPaymentRefundEndpoints.RefundAsync(payments[0].Id.Value, new(tx, amount, key),
                new DefaultHttpContext(), admin.Object, db.Object, gateway.Object, default)
            : await B2BPurchaseOrderRefundEndpoints.RefundAsync(purchases[0].Id, new(amount, key),
                new DefaultHttpContext(), admin.Object, db.Object, gateway.Object, default);
        return ((IStatusCodeHttpResult)result).StatusCode;
    }

    [Fact]
    public async Task ChangedFingerprintRejectsReplayEvenWhenRequestFieldsStillMatch()
    {
        Pay();
        var key = Guid.NewGuid().ToString("N");
        Assert.Equal(200, await Refund(10m, key: key));
        typeof(PaymentRefund).GetProperty(nameof(PaymentRefund.RequestFingerprint))!
            .SetValue(Assert.Single(refunds), new string('0', 64));
        Assert.Equal(409, await Refund(10m, key: key));
        Assert.Single(sent);
    }

    [Fact]
    public async Task AllocationDivergenceBlocksDispatch()
    {
        var payment = Pay();
        typeof(PaymentAllocation).GetProperty(nameof(PaymentAllocation.BusinessId))!
            .SetValue(Assert.Single(payment.Allocations), Guid.NewGuid());
        Assert.True(payment.GetCommissionSnapshot().IsFailure);
        Assert.Equal(409, await Refund(10m));
        Assert.Empty(sent);
    }

    [Fact]
    public async Task UnlinkedHistoricalRefundRequiresReconciliation()
    {
        var payment = Pay();
        var legacy = PaymentRefund.CreatePending(payment.Id.Value, 10m, 1m, "TRY", "legacy", DateTime.UtcNow, "tx0");
        legacy.MarkSucceeded("old", DateTime.UtcNow);
        refunds.Add(legacy);
        Assert.Equal(409, await Refund(1m));
        Assert.Empty(sent);
        Assert.Null(legacy.AllocationId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThreePartialRefundsReverseExactlyTen(bool b2b)
    {
        if (b2b) PaySupplier(); else Pay();
        for (var i = 0; i < 3; i++)
            Assert.Equal(200, await Refund(33.33m));
        Assert.Equal(new[] { 3.33m, 3.34m, 3.33m }, Reversals.Select(x => x.PlatformRevenueAmount));
        Assert.Equal(10m, Reversals.Sum(x => x.PlatformRevenueAmount));
        Assert.Equal(99.99m, sent.Sum(x => x.Amount));
        Assert.All(sent, x =>
        {
            Assert.Equal(b2b ? "supplier-payment" : "tx0", x.Reference);
            Assert.Equal(b2b ? null : "TRY", x.Currency);
            Assert.Equal(33.33m, x.Amount);
        });
        Assert.Equal(400, await Refund(0.01m));
        Assert.Equal(3, sent.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FullRefundAndReplayDispatchAndReverseOnce(bool b2b)
    {
        if (b2b) PaySupplier(); else Pay();
        var key = Guid.NewGuid().ToString("N");
        Assert.Equal(200, await Refund(99.99m, key: key));
        Assert.Equal(200, await Refund(99.99m, key: key));
        Assert.Equal(409, await Refund(99m, key: key));
        Assert.Equal(key, Assert.Single(sent).Key);
        Assert.Equal(10m, Assert.Single(Reversals).PlatformRevenueAmount);
        var refund = Assert.Single(refunds);
        Assert.Equal(99.99m, refund.Amount);
        Assert.Equal(refund.Id, Assert.Single(Reversals).PaymentRefundId);
        Assert.True(refund.MatchesAllocation(Assert.Single(Assert.Single(payments).Allocations)));
        Assert.Equal((short)1, refund.FingerprintVersion);
        Assert.Equal(64, refund.RequestFingerprint!.Length);
    }

    [Fact]
    public async Task ExactHalfCentRoundsAwayFromZeroAndFullRefundConsumesRemainder()
    {
        AddOrder(BusinessId.New(), 0.18m);
        Pay(rate: 16.67m);
        Assert.Equal(200, await Refund(0.03m));
        Assert.Equal(0.01m, Assert.Single(Reversals).PlatformRevenueAmount);
        Assert.Equal(200, await Refund(0.15m));
        Assert.Equal(0.03m, Reversals.Sum(x => x.PlatformRevenueAmount));
    }

    [Fact]
    public async Task PendingItemDoesNotAdvanceOrBlockAnotherItem()
    {
        AddOrder(BusinessId.New(), 20m, 30m);
        Pay();
        var key = Guid.NewGuid().ToString("N");
        outcome = new(false, true, null, "unknown");
        Assert.Equal(202, await Refund(20m, key: key));
        Assert.Equal(202, await Refund(20m, key: key));
        Assert.Equal(409, await Refund(20m, "tx1", key));
        outcome = new(true, false, "confirmed", null);
        Assert.Equal(200, await Refund(30m, "tx1"));
        Assert.Equal(3m, Assert.Single(Reversals).PlatformRevenueAmount);
        Assert.Equal(2, sent.Count);
    }

    [Fact]
    public async Task PaymentTotalAloneCannotProveTheIndividualTransactions()
    {
        AddOrder(BusinessId.New(), 10m, 20m);
        var payment = Pay();
        var tx = payment.GetProviderTransactions();
        var swapped = new[] { tx[0] with { Price = 20m, PaidPrice = 20m }, tx[1] with { Price = 10m, PaidPrice = 10m } };
        typeof(Payment).GetProperty(nameof(Payment.ProviderTransactionsJson))!
            .SetValue(payment, System.Text.Json.JsonSerializer.Serialize(swapped));
        Assert.Equal(409, await Refund(1m));
        Assert.Empty(sent);
    }

    [Fact]
    public async Task ZeroCommissionPartialStillCountsTowardsGross()
    {
        AddOrder(BusinessId.New(), 0.06m);
        Pay();
        Assert.Equal(200, await Refund(0.01m));
        Assert.Empty(Reversals);
        Assert.Equal(400, await Refund(0.06m));
        Assert.Equal(200, await Refund(0.05m));
        Assert.Equal(0.01m, Assert.Single(Reversals).PlatformRevenueAmount);
    }

    [Fact]
    public async Task UsesOriginalCommissionForEachItemIncludingZero()
    {
        AddOrder(BusinessId.New(), 0.05m, 0.06m, 0.06m);
        Pay();
        Assert.Equal(200, await Refund(0.05m));
        Assert.Empty(Reversals);
        Assert.Equal(200, await Refund(0.06m, "tx1"));
        Assert.Equal(200, await Refund(0.06m, "tx2"));
        Assert.Equal(new[] { 0m, 0.01m, 0.01m }, refunds.Select(x => x.PlatformCommissionReversalAmount));
        Assert.Equal(new[] { "tx0", "tx1", "tx2" }, sent.Select(x => x.Reference));
        Assert.Equal(0.02m, Reversals.Sum(x => x.PlatformRevenueAmount));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnlyCompletedRefundsAdvanceRoundingAndUnknownBlocksNewDispatch(bool b2b)
    {
        if (b2b) PaySupplier(); else Pay();
        Assert.Equal(200, await Refund(33.33m));
        outcome = new(false, false, null, "declined");
        Assert.Equal(502, await Refund(33.33m));
        outcome = new(false, true, null, "unknown");
        Assert.Equal(202, await Refund(33.33m));
        Assert.Equal(409, await Refund(1m));
        Assert.Equal(3, sent.Count);
        Assert.Equal(3.34m, refunds.Last().PlatformCommissionReversalAmount);
        Assert.Equal(PaymentRefundStatus.Failed, refunds[1].Status);
        Assert.Equal(PaymentRefundStatus.Pending, refunds[2].Status);
        Assert.Equal(3.33m, Assert.Single(Reversals).PlatformRevenueAmount);
    }

    [Fact]
    public async Task DuplicateProductAcrossItemsCannotBeGuessed()
    {
        var order = AddOrder(BusinessId.New(), 10m);
        AddItem(order, order.Items.Single().ProductId, 10m);
        Pay();
        Assert.Equal(409, await Refund(10m));
        Assert.Empty(sent);
        Assert.Empty(refunds);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OriginalOrderSelectsRecognitionEvenWhenSellerRepeats(bool sameSeller)
    {
        var seller = BusinessId.New();
        AddOrder(seller, 20m);
        var second = AddOrder(sameSeller ? seller : BusinessId.New(), 30m);
        Pay();
        var original = ledger[1];
        Assert.Equal(200, await Refund(30m, "tx1"));
        var reversal = Assert.Single(Reversals);
        Assert.Equal(original.Id, reversal.OriginalEntryId);
        Assert.Equal(second.BusinessId.Value, reversal.BusinessId);
        Assert.Equal(3m, reversal.PlatformRevenueAmount);
        Assert.Equal("tx1", Assert.Single(sent).Reference);
    }

    [Fact]
    public async Task ChangedCurrentBusinessRateDoesNotAffectOriginalCommission()
    {
        var details = BusinessMerchantDetails.Create(MerchantType.Personal, "Test Merchant", "identity",
            null, null, "merchant@example.test", "+12025550102", "Merchant Street", "Batman", "TR", "IBAN");
        var business = Business.Create(BusinessName.Create("Test Merchant"), BusinessType.Grocery,
            details.Value!, customer).Value!;
        Assert.True(business.SetPlatformCommissionRate(10m).IsSuccess);
        db.SetupGet(x => x.Businesses).Returns(Set(new List<Business> { business }));
        AddOrder(business.Id, 100m);
        Pay(rate: business.PlatformCommissionRate);
        Assert.True(business.SetPlatformCommissionRate(20m).IsSuccess);
        Assert.Equal(200, await Refund(50m));
        Assert.Equal(5m, Assert.Single(Reversals).PlatformRevenueAmount);
        db.VerifyGet(x => x.Businesses, Times.Never);
    }

    [Fact]
    public async Task WrongRecognitionCurrencyPreventsDispatch()
    {
        Pay(ledgerCurrency: "USD");
        Assert.Equal(409, await Refund(20m));
        Assert.Empty(sent);
    }

    [Fact]
    public async Task MissingSnapshotPreventsDispatch()
    {
        Pay(snapshot: false);
        Assert.Equal(409, await Refund(20m));
        Assert.Empty(sent);
    }

    [Fact]
    public async Task SupplierRefundUsesStoredCommissionAtMidpoint()
    {
        PaySupplier(10.05m);
        Assert.Equal(200, await Refund(10.05m));
        Assert.Equal(1.01m, Assert.Single(Reversals).PlatformRevenueAmount);
        Assert.Equal("supplier-payment", Assert.Single(sent).Reference);
    }

    [Fact]
    public async Task AmbiguousSupplierPaymentPreventsDispatch()
    {
        var order = PaySupplier();
        var other = Payment.CreateForPurchaseOrder(order.Id, Money.Create(99.99m, Currency.TRY),
            PaymentMethod.Card, 10m).Value!;
        Assert.True(other.MarkAsSucceeded("iyzico", "second-payment").IsSuccess);
        payments.Add(other);
        Assert.Equal(409, await Refund(10m));
        Assert.Empty(sent);
    }

    [Fact]
    public async Task MissingHistoricalLedgerReversalBlocksAnotherRefund()
    {
        Pay();
        Assert.Equal(200, await Refund(20m));
        ledger.RemoveAll(x => x.Kind == PlatformRevenueEntryKind.Reversal);
        Assert.Equal(409, await Refund(20m));
        Assert.Single(sent);
    }

    private static DbSet<T> Set<T>(List<T> rows) where T : class
    {
        var set = new Mock<DbSet<T>>();
        var query = rows.AsQueryable();
        var source = set.As<IQueryable<T>>();
        source.SetupGet(x => x.Provider).Returns(new AsyncProvider<T>(query.Provider));
        source.SetupGet(x => x.Expression).Returns(query.Expression);
        source.SetupGet(x => x.ElementType).Returns(query.ElementType);
        source.Setup(x => x.GetEnumerator()).Returns(() => rows.GetEnumerator());
        set.Setup(x => x.Add(It.IsAny<T>())).Callback<T>(rows.Add);
        return set.Object;
    }

    private sealed class AsyncQuery<T>(Expression expression) : EnumerableQuery<T>(expression),
        IAsyncEnumerable<T>, IQueryable<T>
    {
        IQueryProvider IQueryable.Provider => new AsyncProvider<T>(this);
        public async IAsyncEnumerator<T> GetAsyncEnumerator(CancellationToken ct = default)
        {
            await Task.CompletedTask;
            foreach (var item in (IEnumerable<T>)this) yield return item;
        }
    }

    private sealed class AsyncProvider<T>(IQueryProvider inner) : IAsyncQueryProvider
    {
        public IQueryable CreateQuery(Expression expression) => new AsyncQuery<T>(expression);
        public IQueryable<TElement> CreateQuery<TElement>(Expression expression) => new AsyncQuery<TElement>(expression);
        public object? Execute(Expression expression) => inner.Execute(expression);
        public TResult Execute<TResult>(Expression expression) => inner.Execute<TResult>(expression);
        public TResult ExecuteAsync<TResult>(Expression expression, CancellationToken ct = default) =>
            (TResult)typeof(Task).GetMethod(nameof(Task.FromResult))!
                .MakeGenericMethod(typeof(TResult).GenericTypeArguments[0]).Invoke(null, [inner.Execute(expression)])!;
    }
}
