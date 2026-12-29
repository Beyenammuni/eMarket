using eMarket.Application.Common.Interfaces.Payments;
using eMarket.Application.Sales.Orders.Services;
using eMarket.Application.Sales.Payments.Services;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Catalog.Categories.ValueObjects;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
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
    [Fact]
    public async Task Checkout_VerifiedOnly_ReplayDoesNotDuplicateRevenue_RefundKeyIsUnique()
    {
        await using var db = database.Open();
        var user = Account("checkoutowner","+905000000107");
        var shop = Store(user,"Checkout Shop");
        var branch = Branch.Create(shop.Id,"Main Branch","Demo Address","Batman","Merkez",
            user.PhoneNumber.Value,null,null,true).Value!;
        var category = Category.Create(shop.Id.Value,CategoryName.Create("Demo Category")).Value!;
        static Money Price() => Money.Create(100m,Currency.TRY);
        var product = Product.Create(shop.Id,category.Id,ProductName.Create("Sample Product"),
            ProductDescription.Create("Checkout test product"),Price(),Sku.Create("CHK-DEMO")).Value!;
        var address = DeliveryAddress.Create("Demo Customer",user.PhoneNumber.Value,"Test address","Batman",
            "Merkez","72000","Test","Test Street","1","1",null,null).Value!;
        var order = Order.Create(user.Id,shop.Id,branch.Id,address,0m).Value!;
        Assert.True(order.AddItem(product.Id,product.Name.Value,Price(),Money.Zero(Currency.TRY),Price(),1).IsSuccess);
        var payment = Payment.Create(order.Id.Value,Price(),PaymentMethod.Card,10m).Value!;
        Assert.True(payment.SetCheckoutSession("fixture-token",DateTime.UtcNow.AddMinutes(5)).IsSuccess);
        db.AddRange(user,shop,branch,category,product,order,payment);
        await db.SaveChangesAsync();

        var unit = new UnitOfWork(db);
        var service = new OrderPaymentConfirmationService(new OrderRepository(db),new MockPaymentGateway(),unit,
            new OrderStockReleaseService(db,unit),NullLogger<OrderPaymentConfirmationService>.Instance,db);
        var evidence = new PaymentCheckoutResult(true,"fixture-payment",null,payment.Id.Value.ToString(),
            order.Id.Value.ToString(),"100.00","100.00","TRY")
            { VerificationStatus = PaymentVerificationStatus.Succeeded, FraudStatus = 1 };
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
        Assert.Equal(OrderStatus.Paid,(await db.Orders.SingleAsync(x=>x.Id == order.Id)).Status);
        Assert.Equal(1,await db.PlatformRevenueLedgerEntries.CountAsync(x=>x.SourceId == payment.Id.Value));
        PaymentRefund Partial() => PaymentRefund.CreatePending(payment.Id.Value,12m,1.2m,"TRY",
            "partial-"+payment.Id.Value,DateTime.UtcNow,"test-transaction");
        db.PaymentRefunds.Add(Partial());
        await db.SaveChangesAsync();
        db.PaymentRefunds.Add(Partial());
        var duplicate = await Assert.ThrowsAsync<DbUpdateException>(()=>db.SaveChangesAsync());
        Assert.True(duplicate.InnerException is Microsoft.Data.SqlClient.SqlException { Number: 2601 or 2627 });
    }
}
