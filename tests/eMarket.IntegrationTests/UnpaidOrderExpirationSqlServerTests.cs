using eMarket.Application.Sales.Orders.Services;
using eMarket.Application.Sales.Orders.Services;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Identity;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Payments;
using eMarket.Domain.Revenue;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders.ValueObjects;
using eMarket.Infrastructure.Persistence;
using eMarket.Infrastructure.Persistence.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace eMarket.IntegrationTests;

public sealed class UnpaidOrderExpirationSqlServerTests
{
    [Fact]
    public async Task SqlServer_ListsEveryExpiredUnpaidOrderIncludingOrdersWithoutPaymentRows_AndRestoresStockOnce()
    {
        var configuredConnection = Environment.GetEnvironmentVariable("EMARKET_TEST_SQLSERVER");
        Assert.False(string.IsNullOrWhiteSpace(configuredConnection),
            "EMARKET_TEST_SQLSERVER must point to a disposable SQL Server test instance.");

        var masterBuilder = new SqlConnectionStringBuilder(configuredConnection)
        {
            InitialCatalog = "master",
            ConnectTimeout = 30
        };
        var databaseName = $"PazoraExpiration_{Guid.NewGuid():N}";
        var quotedDatabaseName = $"[{databaseName}]";

        await using (var master = new SqlConnection(masterBuilder.ConnectionString))
        {
            await OpenWithRetryAsync(master);
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE {quotedDatabaseName};";
            await create.ExecuteNonQueryAsync();
        }

        try
        {
            var databaseBuilder = new SqlConnectionStringBuilder(masterBuilder.ConnectionString)
            {
                InitialCatalog = databaseName
            };
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(databaseBuilder.ConnectionString)
                .Options;

            await using var db = new AppDbContext(options);
            await db.Database.MigrateAsync();

            // Historical failed attempts remain allowed, while SQL Server
            // rejects a second concurrently-pending attempt for the same subscription.
            var testSubscriptionId = Guid.NewGuid();
            var historicalAttemptResult = Payment.Create(
                null,
                testSubscriptionId,
                Money.Create(25m, Currency.TRY),
                PaymentMethod.Card,
                10m);
            Assert.True(historicalAttemptResult.IsSuccess);
            Assert.True(historicalAttemptResult.Value!.MarkAsFailed().IsSuccess);
            db.Payments.Add(historicalAttemptResult.Value!);

            var pendingAttemptResult = Payment.Create(
                null,
                testSubscriptionId,
                Money.Create(25m, Currency.TRY),
                PaymentMethod.Card,
                10m);
            Assert.True(pendingAttemptResult.IsSuccess);
            db.Payments.Add(pendingAttemptResult.Value!);
            await db.SaveChangesAsync();

            var duplicatePendingAttemptResult = Payment.Create(
                null,
                testSubscriptionId,
                Money.Create(25m, Currency.TRY),
                PaymentMethod.Card,
                10m);
            Assert.True(duplicatePendingAttemptResult.IsSuccess);
            await using (var duplicateSubscriptionPaymentDb = new AppDbContext(options))
            {
                duplicateSubscriptionPaymentDb.Payments.Add(
                    duplicatePendingAttemptResult.Value!);
                await Assert.ThrowsAsync<DbUpdateException>(
                    () => duplicateSubscriptionPaymentDb.SaveChangesAsync());
            }

            // Payment.UpdatedAt is an optimistic concurrency token. Two
            // callback workers that load the same pending payment cannot both
            // commit a success transition.
            var callbackPaymentResult = Payment.Create(
                null,
                Guid.NewGuid(),
                Money.Create(30m, Currency.TRY),
                PaymentMethod.Card,
                10m);
            Assert.True(callbackPaymentResult.IsSuccess);
            db.Payments.Add(callbackPaymentResult.Value!);
            await db.SaveChangesAsync();

            await using (var callbackDbA = new AppDbContext(options))
            await using (var callbackDbB = new AppDbContext(options))
            {
                var callbackPaymentA = await callbackDbA.Payments.SingleAsync(
                    x => x.Id == callbackPaymentResult.Value!.Id);
                var callbackPaymentB = await callbackDbB.Payments.SingleAsync(
                    x => x.Id == callbackPaymentResult.Value!.Id);

                Assert.True(callbackPaymentA.MarkAsSucceeded(
                    "iyzico", "subscription-ref-concurrency").IsSuccess);
                Assert.True(callbackPaymentB.MarkAsSucceeded(
                    "iyzico", "subscription-ref-concurrency").IsSuccess);

                await callbackDbA.SaveChangesAsync();
                await Assert.ThrowsAsync<eMarket.SharedKernel.Exceptions.ConcurrencyException>(
                    () => callbackDbB.SaveChangesAsync());
            }

            // The unique ledger idempotency key is the final database
            // guard if two callback workers race past the application-level
            // existence check for the same financial recognition.
            var ledgerSourceId = Guid.NewGuid();
            const string ledgerIdempotencyKey = "H6:SQLSERVER:LEDGER:RETRY";
            db.PlatformRevenueLedgerEntries.Add(
                PlatformRevenueLedgerEntry.Recognize(
                    PlatformRevenueCategory.B2CMarketplaceCommission,
                    "Payment",
                    ledgerSourceId,
                    null,
                    10m,
                    1m,
                    "TRY",
                    ledgerIdempotencyKey,
                    "iyzico",
                    "provider-payment-ledger-test",
                    DateTime.UtcNow));
            await db.SaveChangesAsync();

            await using (var duplicateLedgerDb = new AppDbContext(options))
            {
                duplicateLedgerDb.PlatformRevenueLedgerEntries.Add(
                    PlatformRevenueLedgerEntry.Recognize(
                        PlatformRevenueCategory.B2CMarketplaceCommission,
                        "Payment",
                        ledgerSourceId,
                        null,
                        10m,
                        1m,
                        "TRY",
                        ledgerIdempotencyKey,
                        "iyzico",
                        "provider-payment-ledger-test",
                        DateTime.UtcNow));
                await Assert.ThrowsAsync<DbUpdateException>(
                    () => duplicateLedgerDb.SaveChangesAsync());
            }

            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE [dbo].[Orders] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[BranchInventories] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[Payments] NOCHECK CONSTRAINT ALL;");

            var branchId = BranchId.New();
            var productId = ProductId.New();
            var businessId = BusinessId.New();
            var oldOrders = new List<Order>();

            // 60 unpaid orders have no Payment row (including the same
            // persistence shape used by subscription-generated orders).
            for (var index = 0; index < 61; index++)
            {
                var address = CreateAddress();
                var orderResult = Order.Create(
                    UserId.New(),
                    businessId,
                    branchId,
                    address,
                    0m);

                Assert.True(orderResult.IsSuccess);
                var order = orderResult.Value!;
                AddItem(order, productId, $"Expiration product {index}");
                oldOrders.Add(order);
            }

            // This order is still within the 15-minute unpaid window.
            var recentResult = Order.Create(
                UserId.New(), businessId, branchId, CreateAddress(), 0m);
            Assert.True(recentResult.IsSuccess);
            var recentOrder = recentResult.Value!;
            AddItem(recentOrder, productId, "Recent order");

            // A paid order must never be returned as an unpaid expiration candidate.
            var paidResult = Order.Create(
                UserId.New(), businessId, branchId, CreateAddress(), 0m);
            Assert.True(paidResult.IsSuccess);
            var paidOrder = paidResult.Value!;
            AddItem(paidOrder, productId, "Paid order");
            Assert.True(paidOrder.MarkAsPaid().IsSuccess);

            var branchInventory = BranchInventory.Create(branchId, productId, null, 0);
            db.Orders.AddRange(oldOrders);
            db.Orders.AddRange(recentOrder, paidOrder);
            db.BranchInventories.Add(branchInventory);

            // One regular unpaid order has a Payment row but no checkout session.
            var sessionlessPaymentResult = Payment.Create(
                oldOrders[0].Id.Value,
                Money.Create(10m, Currency.TRY),
                PaymentMethod.Card,
                10m);
            Assert.True(sessionlessPaymentResult.IsSuccess);
            var sessionlessPayment = sessionlessPaymentResult.Value!;

            // An unrelated B2B payment has no OrderId. It must not occupy an
            // order-expiration batch slot or prevent B2C/subscription cleanup.
            var b2bPayment = Payment.CreateForPurchaseOrder(
                Guid.NewGuid(),
                Money.Create(10m, Currency.TRY),
                PaymentMethod.Card,
                10m);
            Assert.True(b2bPayment.IsSuccess);
            db.Payments.AddRange(sessionlessPayment, b2bPayment.Value!);
            await db.SaveChangesAsync();

            // The filtered active-payment index also arbitrates parallel B2B
            // checkout reservations for the same supplier purchase order.
            await using (var duplicateB2bPaymentDb = new AppDbContext(options))
            {
                var duplicateB2bPaymentResult = Payment.CreateForPurchaseOrder(
                    b2bPayment.Value!.PurchaseOrderId!.Value,
                    Money.Create(10m, Currency.TRY),
                    PaymentMethod.Card,
                    10m);
                Assert.True(duplicateB2bPaymentResult.IsSuccess);
                duplicateB2bPaymentDb.Payments.Add(duplicateB2bPaymentResult.Value!);
                await Assert.ThrowsAsync<DbUpdateException>(
                    () => duplicateB2bPaymentDb.SaveChangesAsync());
            }

            // The database unique index on Payments.OrderId is the final
            // guard against two concurrent requests reserving payment for the
            // same order before either request reaches the provider gateway.
            await using (var duplicatePaymentDb = new AppDbContext(options))
            {
                var duplicatePaymentResult = Payment.Create(
                    oldOrders[0].Id.Value,
                    Money.Create(10m, Currency.TRY),
                    PaymentMethod.Card,
                    10m);
                Assert.True(duplicatePaymentResult.IsSuccess);
                duplicatePaymentDb.Payments.Add(duplicatePaymentResult.Value!);
                await Assert.ThrowsAsync<DbUpdateException>(
                    () => duplicatePaymentDb.SaveChangesAsync());
            }

            var oldIds = oldOrders.Select(x => x.Id.Value).ToArray();
            foreach (var oldId in oldIds)
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE [dbo].[Orders] SET [CreatedAt] = DATEADD(MINUTE, -30, SYSUTCDATETIME()) WHERE [Id] = {oldId}");
            }

            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE [dbo].[Payments] SET [CreatedAt] = DATEADD(MINUTE, -30, SYSUTCDATETIME()) WHERE [Id] IN ({sessionlessPayment.Id.Value}, {b2bPayment.Value!.Id.Value})");

            db.ChangeTracker.Clear();

            var repository = new OrderRepository(db);
            var expirationCutoff = DateTime.UtcNow.AddMinutes(-15);
            var candidates = await repository.GetExpiredPendingOrderIdsAsync(
                expirationCutoff);

            Assert.Equal(61, candidates.Count);
            Assert.Equal(61, candidates.Distinct().Count());
            Assert.All(oldIds, id => Assert.Contains(id, candidates));
            Assert.DoesNotContain(recentOrder.Id.Value, candidates);
            Assert.DoesNotContain(paidOrder.Id.Value, candidates);

            var expiredOrders = await db.Orders
                .Include(x => x.Items)
                .Where(x =>
                    x.Status == OrderStatus.PendingPayment &&
                    !x.StockReleased &&
                    x.CreatedAt <= expirationCutoff)
                .ToListAsync();

            var persistedSessionlessPayment = await db.Payments.SingleAsync(
                x => x.Id == sessionlessPayment.Id);
            Assert.Equal(PaymentStatus.Pending, persistedSessionlessPayment.Status);
            Assert.Null(persistedSessionlessPayment.CheckoutToken);
            Assert.True(persistedSessionlessPayment.MarkAsFailed().IsSuccess);

            // Load one order in a second DbContext before the first release.
            // This deliberately retains a stale StockReleased=false and RowVersion
            // snapshot to model two worker scopes racing/retrying the same order.
            await using var retryDb = new AppDbContext(options);
            var staleOrderForRetry = await retryDb.Orders
                .Include(x => x.Items)
                .SingleAsync(x => x.Id == oldOrders[0].Id);

            var releaseService = new OrderStockReleaseService(
                db,
                new UnitOfWork(db));

            var releaseResult = await releaseService.ReleaseManyAsync(expiredOrders);
            Assert.True(releaseResult.IsSuccess);

            // A retry using the stale entity must be a successful no-op. It
            // must not restore the same inventory quantity or FEFO allocations.
            var retryReleaseService = new OrderStockReleaseService(
                retryDb,
                new UnitOfWork(retryDb));
            var retryResult = await retryReleaseService.ReleaseAsync(staleOrderForRetry);
            Assert.True(retryResult.IsSuccess);

            db.ChangeTracker.Clear();

            var restoredInventory = await db.BranchInventories.SingleAsync(
                x => x.BranchId == branchId && x.ProductId == productId);
            Assert.Equal(61, restoredInventory.Quantity);
            Assert.Equal(0, restoredInventory.ReservedQuantity);

            var restoredOrders = await db.Orders
                .Where(x => x.CreatedAt <= expirationCutoff)
                .ToListAsync();
            Assert.Equal(61, restoredOrders.Count);
            Assert.All(restoredOrders, order =>
            {
                Assert.Equal(OrderStatus.Cancelled, order.Status);
                Assert.True(order.StockReleased);
            });

            var persistedFailedPayment = await db.Payments.SingleAsync(
                x => x.Id == sessionlessPayment.Id);
            Assert.Equal(PaymentStatus.Failed, persistedFailedPayment.Status);

            var secondPassCandidates = await repository.GetExpiredPendingOrderIdsAsync(
                expirationCutoff);
            Assert.Empty(secondPassCandidates);
        }
        finally
        {
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await OpenWithRetryAsync(master);
            await using var drop = master.CreateCommand();
            drop.CommandText =
                $"IF DB_ID(N'{databaseName}') IS NOT NULL " +
                $"BEGIN ALTER DATABASE {quotedDatabaseName} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; " +
                $"DROP DATABASE {quotedDatabaseName}; END;";
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static void AddItem(Order order, ProductId productId, string productName)
    {
        var result = order.AddItem(
            productId,
            productName,
            Money.Create(10m, Currency.TRY),
            Money.Zero(Currency.TRY),
            Money.Create(10m, Currency.TRY),
            1);

        Assert.True(result.IsSuccess);
    }

    private static DeliveryAddress CreateAddress()
    {
        var result = DeliveryAddress.Create(
            "Integration Test Customer",
            "+905000000000",
            "Test address",
            "Batman",
            "Merkez",
            "72000",
            "Test",
            "Test Street",
            "1",
            "1",
            null,
            null);

        Assert.True(result.IsSuccess);
        return result.Value!;
    }

    private static async Task OpenWithRetryAsync(SqlConnection connection)
    {
        Exception? lastError = null;
        for (var attempt = 0; attempt < 30; attempt++)
        {
            try
            {
                await connection.OpenAsync();
                return;
            }
            catch (SqlException exception)
            {
                lastError = exception;
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }

        throw new InvalidOperationException(
            "SQL Server did not become ready within 60 seconds.",
            lastError);
    }
}

