using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Application.Sales.Orders.Services;
using eMarket.Application.Sales.Payments.Services;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Catalog.Categories.ValueObjects;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Payments;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders.ValueObjects;
using eMarket.Infrastructure.Payments;
using eMarket.Infrastructure.Persistence;
using eMarket.Infrastructure.Persistence.Repositories;
using eMarket.SharedKernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace eMarket.IntegrationTests;

public sealed partial class BackendSqlTests
{
    private static async Task<(Order Order, Payment Payment, OrderPaymentConfirmationService Service,
        PaymentCheckoutResult Evidence)> SeedCheckoutAsync(AppDbContext db, string owner, string phone, bool withSnapshot)
    {
        var user = Account(owner, phone);
        var shop = Store(user, "Checkout " + owner);
        var branch = Branch.Create(shop.Id,"Main Branch","Demo Address","Batman","Merkez",
            user.PhoneNumber.Value,null,null,true).Value!;
        var category = Category.Create(shop.Id.Value,CategoryName.Create("Demo Category")).Value!;
        static Money Price() => Money.Create(100m,Currency.TRY);
        var product = Product.Create(shop.Id,category.Id,ProductName.Create("Sample Product"),
            ProductDescription.Create("Checkout test product"),Price(),Sku.Create("CHK-" + phone[^3..])).Value!;
        var address = DeliveryAddress.Create("Demo Customer",user.PhoneNumber.Value,"Test address","Batman",
            "Merkez","72000","Test","Test Street","1","1",null,null).Value!;
        var order = Order.Create(user.Id,shop.Id,branch.Id,address,0m).Value!;
        Assert.True(order.AddItem(product.Id,product.Name.Value,Price(),Money.Zero(Currency.TRY),Price(),1).IsSuccess);
        var payment = Payment.Create(order.Id.Value,Price(),PaymentMethod.Card,10m).Value!;
        var item = Assert.Single(order.Items);
        if (withSnapshot)
        {
            var line = CommissionSnapshotLine.Create(order.Id.Value, shop.Id.Value, item.Id,
                product.Id.Value, item.UnitPrice.Amount * item.Quantity, 10m, item.UnitPrice.Currency);
            Assert.True(payment.SetCommissionSnapshot(new[] { line }).IsSuccess);
        }
        Assert.True(payment.SetCheckoutSession("fixture-token",DateTime.UtcNow.AddMinutes(5)).IsSuccess);
        db.BranchInventories.Add(BranchInventory.Create(branch.Id, product.Id, null, 0));
        db.AddRange(user,shop,branch,category,product,order,payment);
        await db.SaveChangesAsync();

        var unit = new UnitOfWork(db);
        var service = new OrderPaymentConfirmationService(new OrderRepository(db),new MockPaymentGateway(),unit,
            new OrderStockReleaseService(db,unit),NullLogger<OrderPaymentConfirmationService>.Instance,db);
        var evidence = new PaymentCheckoutResult(true,"fixture-" + owner,null,payment.Id.Value.ToString(),
            order.Id.Value.ToString(),"100.00","100.00","TRY")
        {
            VerificationStatus = PaymentVerificationStatus.Succeeded,
            FraudStatus = 1,
            PaymentTransactions = new[] { new PaymentTransactionReference(
                product.Id.Value.ToString(), "test-" + owner, 100m, 100m) }
        };
        return (order, payment, service, evidence);
    }

    [Fact]
    public async Task Checkout_VerifiedOnly_ReplayDoesNotDuplicateRevenue_RefundKeyIsUnique()
    {
        await using var db = database.Open();
        var (order, payment, service, evidence) =
            await SeedCheckoutAsync(db, "checkoutowner", "+905000000107", withSnapshot: true);
        var snapshot = payment.CommissionSnapshotJson;
        Assert.True((await service.ConfirmAsync(payment,"wrong",default,evidence)).IsFailure);
        Assert.True((await service.ConfirmAsync(payment,"fixture-token",default,evidence with { BasketId = "other" })).IsFailure);
        Assert.True((await service.ConfirmAsync(payment,"fixture-token",default,evidence with { PaidPrice = "50" })).IsFailure);
        Assert.True((await service.ConfirmAsync(payment,"fixture-token",default)).IsFailure);
        Assert.Equal(OrderStatus.PendingPayment,order.Status);
        await using var competing = database.Open();
        var stale = await competing.Payments.SingleAsync(x=>x.Id == payment.Id);
        Assert.True((await service.ConfirmAsync(payment,"fixture-token",default,evidence)).IsSuccess);
        Assert.True((await service.ConfirmAsync(payment,"fixture-token",default,evidence)).IsSuccess);
        Assert.True(stale.MarkAsFailed().IsSuccess);
        await Assert.ThrowsAsync<ConcurrencyException>(() => competing.SaveChangesAsync());
        db.ChangeTracker.Clear();
        var saved = await db.Payments.SingleAsync(x => x.Id == payment.Id);
        Assert.Equal(PaymentStatus.Succeeded, saved.Status);
        Assert.Equal(snapshot, saved.CommissionSnapshotJson);
        Assert.Equal(Assert.Single(evidence.PaymentTransactions), Assert.Single(saved.GetProviderTransactions()));
        var entry = await db.PlatformRevenueLedgerEntries.SingleAsync(x => x.SourceId == payment.Id.Value);
        Assert.Equal(100m, entry.GrossTransactionAmount);
        Assert.Equal(10m, entry.PlatformRevenueAmount);
        Assert.Equal(OrderStatus.Paid,(await db.Orders.SingleAsync(x=>x.Id == order.Id)).Status);
        Assert.Equal(1,await db.PlatformRevenueLedgerEntries.CountAsync(x=>x.SourceId == payment.Id.Value));
        PaymentRefund Partial() => PaymentRefund.Reserve(payment.Allocations.Single(),12m,1.2m,
            "partial-"+payment.Id.Value,DateTime.UtcNow,evidence.PaymentTransactions[0].PaymentTransactionId);
        var attempt = Partial();
        attempt.MarkFailed("declined", DateTime.UtcNow);
        db.PaymentRefunds.Add(attempt);
        await db.SaveChangesAsync();
        db.PaymentRefunds.Add(Partial());
        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(()=>db.SaveChangesAsync());
        Assert.True(duplicate.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 });
    }

    [Fact]
    public async Task LegacyCheckout_VerifiedSuccessWithoutSnapshot_RequiresReconciliation()
    {
        await using var db = database.Open();
        var (order, payment, service, evidence) =
            await SeedCheckoutAsync(db, "legacyowner", "+905000000110", withSnapshot: false);
        Assert.Equal(PaymentStatus.Pending, payment.Status);
        Assert.Null(payment.CommissionSnapshotJson);

        var result = await service.ConfirmAsync(payment, "fixture-token", default, evidence);

        Assert.True(result.IsFailure);
        Assert.Equal("Payment.MissingCommissionSnapshot", result.Error.Code);
        Assert.False(db.ChangeTracker.HasChanges());
        db.ChangeTracker.Clear();
        var saved = await db.Payments.SingleAsync(x => x.Id == payment.Id);
        Assert.Equal(PaymentStatus.Pending, saved.Status);
        Assert.Null(saved.CommissionSnapshotJson);
        Assert.Null(saved.CommissionSnapshotCreatedAtUtc);
        Assert.Equal(OrderStatus.PendingPayment, (await db.Orders.SingleAsync(x => x.Id == order.Id)).Status);
        Assert.False(await db.PlatformRevenueLedgerEntries.AnyAsync(x => x.SourceId == payment.Id.Value));
    }

    [Fact]
    public async Task LegacyCheckout_ConfirmedFailureWithoutSnapshot_CancelsAndRestoresStockOnce()
    {
        await using var db = database.Open();
        var (order, payment, service, evidence) =
            await SeedCheckoutAsync(db, "declinedowner", "+905000000111", withSnapshot: false);
        var failed = evidence with
        {
            IsSuccess = false,
            VerificationStatus = PaymentVerificationStatus.Failed,
            FraudStatus = -1,
            PaymentTransactions = Array.Empty<PaymentTransactionReference>()
        };

        Assert.True((await service.ConfirmAsync(payment, "fixture-token", default, failed)).IsSuccess);
        Assert.True((await service.ConfirmAsync(payment, "fixture-token", default, failed)).IsFailure);
        var productId = Assert.Single(order.Items).ProductId;
        db.ChangeTracker.Clear();
        var saved = await db.Payments.SingleAsync(x => x.Id == payment.Id);
        Assert.Equal(PaymentStatus.Failed, saved.Status);
        Assert.Null(saved.CommissionSnapshotJson);
        var cancelled = await db.Orders.SingleAsync(x => x.Id == order.Id);
        Assert.Equal(OrderStatus.Cancelled, cancelled.Status);
        Assert.True(cancelled.StockReleased);
        var stock = await db.BranchInventories.SingleAsync(x => x.BranchId == order.BranchId && x.ProductId == productId);
        Assert.Equal(1, stock.Quantity);
        Assert.False(await db.PlatformRevenueLedgerEntries.AnyAsync(x => x.SourceId == payment.Id.Value));
    }
}
