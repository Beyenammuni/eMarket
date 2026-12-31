using eMarket.Domain.Businesses;
using eMarket.Domain.Common;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Identity;
using eMarket.Domain.Payments;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders.ValueObjects;
using eMarket.Infrastructure.Persistence;
using eMarket.Infrastructure.Persistence.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace eMarket.IntegrationTests;

public sealed class PaymentOrderQuerySqlServerTests
{
    [Fact]
    public async Task Converted_order_and_payment_id_queries_execute_on_sql_server()
    {
        var configuredConnection = Environment.GetEnvironmentVariable("EMARKET_TEST_SQLSERVER");
        Assert.False(string.IsNullOrWhiteSpace(configuredConnection),
            "EMARKET_TEST_SQLSERVER must point to a disposable SQL Server test instance.");

        var masterBuilder = new SqlConnectionStringBuilder(configuredConnection)
        {
            InitialCatalog = "master",
            ConnectTimeout = 30
        };
        var databaseName = $"PaymentQuery_{Guid.NewGuid():N}";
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

            // Orders use synthetic identity references in this isolated database.
            // Disable only their FK checks; the real SQL Server schema and queries
            // remain in use, and this database is dropped in the finally block.
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE [dbo].[Orders] NOCHECK CONSTRAINT ALL;");

            var businessId = BusinessId.New();
            var branchId = BranchId.New();
            var address = DeliveryAddress.Create(
                "Integration Test Customer", "+905000000000",
                "Test address", "Batman", "Merkez", "72000",
                "Test", "Test Street", "1", "1", null, null);
            Assert.True(address.IsSuccess);

            var checkoutId = Guid.NewGuid();
            var checkoutOrderA = Order.Create(
                UserId.New(), businessId, branchId, address.Value!, 0m, checkoutId).Value!;
            var checkoutOrderB = Order.Create(
                UserId.New(), businessId, branchId, address.Value!, 0m, checkoutId).Value!;
            var standaloneOrder = Order.Create(
                UserId.New(), businessId, branchId, address.Value!, 0m).Value!;

            db.Orders.AddRange(checkoutOrderA, checkoutOrderB, standaloneOrder);
            await db.SaveChangesAsync();

            var primaryOrderId = await db.Orders
                .AsNoTracking()
                .Where(order => order.CheckoutId == checkoutId)
                .OrderBy(order => order.Id)
                .Select(order => order.Id)
                .FirstAsync();

            var paymentResult = Payment.Create(
                primaryOrderId.Value,
                Money.Create(100m, Currency.TRY),
                PaymentMethod.Card,
                10m);
            Assert.True(paymentResult.IsSuccess);
            var payment = paymentResult.Value!;
            db.Payments.Add(payment);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();

            // PaymentRepository.GetByOrderIdAsync: order lookup, primary order
            // resolution, then payment lookup all execute against SQL Server.
            var repository = new PaymentRepository(db);
            var resolvedPayment = await repository.GetByOrderIdAsync(checkoutOrderB.Id.Value);
            Assert.NotNull(resolvedPayment);
            Assert.Equal(payment.Id, resolvedPayment.Id);

            // Same converted-key predicates used by the B2B callback and B2C refund.
            var callbackPayment = await db.Payments
                .FirstOrDefaultAsync(x => x.Id == PaymentId.Create(payment.Id.Value));
            Assert.NotNull(callbackPayment);

            var refundOrder = await db.Orders
                .FirstOrDefaultAsync(x => x.Id == OrderId.Create(payment.OrderId!.Value));
            Assert.NotNull(refundOrder);
            Assert.Equal(primaryOrderId, refundOrder.Id);

            // Exercise the converted-ID filter used by both sales reports, including
            // the standalone-order fallback and the shared checkout grouping.
            var businessOrders = await db.Orders
                .AsNoTracking()
                .Where(order => order.BusinessId == businessId)
                .ToListAsync();

            var checkoutIds = businessOrders
                .Select(order => order.CheckoutId ?? order.Id.Value)
                .Distinct()
                .ToArray();
            var standaloneOrderIds = checkoutIds
                .Select(OrderId.Create)
                .ToArray();

            var checkoutOrderReferences = await db.Orders
                .AsNoTracking()
                .Where(order =>
                    (order.CheckoutId.HasValue && checkoutIds.Contains(order.CheckoutId.Value)) ||
                    (!order.CheckoutId.HasValue && standaloneOrderIds.Contains(order.Id)))
                .OrderBy(order => order.Id)
                .Select(order => new { order.Id, order.CheckoutId })
                .ToListAsync();

            var checkoutOrderKeys = checkoutOrderReferences
                .Select(order => new
                {
                    OrderId = order.Id.Value,
                    CheckoutId = order.CheckoutId ?? order.Id.Value
                })
                .ToList();

            Assert.Equal(3, checkoutOrderKeys.Count);
            var primaryOrderIds = checkoutOrderKeys
                .GroupBy(order => order.CheckoutId)
                .Select(group => group.First().OrderId)
                .Distinct()
                .ToArray();

            var reportPayments = await db.Payments
                .AsNoTracking()
                .Where(candidate =>
                    candidate.Status == PaymentStatus.Pending &&
                    candidate.OrderId.HasValue &&
                    primaryOrderIds.Contains(candidate.OrderId.Value))
                .ToListAsync();

            Assert.Contains(reportPayments, candidate => candidate.Id == payment.Id);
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
            catch (SqlException ex)
            {
                lastError = ex;
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }

        throw new InvalidOperationException(
            "SQL Server did not become ready within 60 seconds.", lastError);
    }
}
