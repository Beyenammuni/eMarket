using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Sales.Orders;
using eMarket.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace eMarket.IntegrationTests;

public sealed class PazoraSqlServerMigrationLifecycleTests
{
    private const string LatestMigration = "20261218183000_AddOrderLotAllocations";
    private const string PreviousMigration = "20261218181500_AddProducerSupplyOffers";

    [Fact]
    public async Task SqlServer_MigratesRollsBackAndPersistsExactLotConsumptionAndRestoration()
    {
        var configuredConnection = Environment.GetEnvironmentVariable("EMARKET_TEST_SQLSERVER");
        Assert.False(string.IsNullOrWhiteSpace(configuredConnection),
            "EMARKET_TEST_SQLSERVER must point to a disposable SQL Server test instance.");

        var masterBuilder = new SqlConnectionStringBuilder(configuredConnection)
        {
            InitialCatalog = "master",
            ConnectTimeout = 30
        };
        var databaseName = $"PazoraIntegration_{Guid.NewGuid():N}";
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

            // Apply every migration from the repository, not EnsureCreated.
            await db.Database.MigrateAsync();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            Assert.Contains(LatestMigration, applied);

            var schemaObjects = await ReadSchemaObjectsAsync(db);
            Assert.Contains("InventoryLots", schemaObjects);
            Assert.Contains("ProducerSupplyOffers", schemaObjects);
            Assert.Contains("OrderLotAllocations", schemaObjects);

            // Exercise rollback of the last migration and a clean re-apply.
            await db.Database.MigrateAsync(PreviousMigration);
            schemaObjects = await ReadSchemaObjectsAsync(db);
            Assert.DoesNotContain("OrderLotAllocations", schemaObjects);

            await db.Database.MigrateAsync();
            schemaObjects = await ReadSchemaObjectsAsync(db);
            Assert.Contains("OrderLotAllocations", schemaObjects);

            // This test isolates the persisted lot/order-allocation lifecycle.
            // Foreign keys are disabled only in this disposable database because
            // full Business/Branch/Product/Order aggregate fixtures are tested separately.
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE [dbo].[InventoryLots] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[OrderLotAllocations] NOCHECK CONSTRAINT ALL;");

            var now = DateTime.UtcNow;
            var lot = InventoryLot.Receive(
                BranchId.Create(Guid.NewGuid()),
                ProductId.Create(Guid.NewGuid()),
                null,
                $"IT-{Guid.NewGuid():N}",
                now,
                DateOnly.FromDateTime(now).AddDays(20),
                10,
                "Integration test cold storage");
            lot.VerifyStorage("Verified by SQL Server integration test", now.AddSeconds(1));

            db.InventoryLots.Add(lot);
            await db.SaveChangesAsync();

            var orderId = OrderId.New();
            var allocation = OrderLotAllocation.Create(orderId, lot, 4, now.AddSeconds(2));
            lot.ConsumeForOrder(4, DateOnly.FromDateTime(now), now.AddSeconds(2));
            db.OrderLotAllocations.Add(allocation);
            await db.SaveChangesAsync();

            db.ChangeTracker.Clear();
            var persistedLot = await db.InventoryLots.SingleAsync(x => x.Id == lot.Id);
            var persistedAllocation = await db.OrderLotAllocations.SingleAsync(x =>
                x.OrderId == orderId && x.LotId == lot.Id);

            Assert.Equal(6, persistedLot.QuantityRemaining);
            Assert.Equal(4, persistedAllocation.Quantity);
            Assert.Null(persistedAllocation.RestoredAtUtc);

            var restoredAt = now.AddSeconds(3);
            persistedLot.RestoreConsumedQuantity(persistedAllocation.Quantity, restoredAt);
            persistedAllocation.MarkRestored(restoredAt);
            await db.SaveChangesAsync();

            db.ChangeTracker.Clear();
            var restoredLot = await db.InventoryLots.SingleAsync(x => x.Id == lot.Id);
            var restoredAllocation = await db.OrderLotAllocations.SingleAsync(x =>
                x.OrderId == orderId && x.LotId == lot.Id);

            Assert.Equal(10, restoredLot.QuantityRemaining);
            Assert.Equal(restoredAt, restoredAllocation.RestoredAtUtc);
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

    private static async Task<HashSet<string>> ReadSchemaObjectsAsync(AppDbContext db)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText =
            "SELECT [name] FROM sys.tables WHERE [name] IN " +
            "('InventoryLots', 'ProducerSupplyOffers', 'OrderLotAllocations');";

        if (command.Connection!.State != System.Data.ConnectionState.Open)
            await command.Connection.OpenAsync();

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            names.Add(reader.GetString(0));

        return names;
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

        throw new InvalidOperationException("SQL Server did not become ready within 60 seconds.", lastError);
    }
}
