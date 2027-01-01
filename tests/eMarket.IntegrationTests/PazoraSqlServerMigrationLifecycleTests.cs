using eMarket.Application.Sales.Orders.Services;
using eMarket.Domain.Businesses;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Common;
using eMarket.Domain.Identity;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Procurement;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Sales.Orders.ValueObjects;
using eMarket.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Microsoft.EntityFrameworkCore.Metadata;

namespace eMarket.IntegrationTests;

public sealed class PazoraSqlServerMigrationLifecycleTests
{
    private const string LatestMigration = "20270101000000_RepairSupplierPurchaseOrderDestinationBranchIndex";
    private const string PreviousMigration = "20261229210000_AddCommissionSnapshot";

    [Fact]
    public async Task SqlServer_MigratesAndRunsFefoOrderCancellationRestorationLifecycle()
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

            // Keep the model snapshot and runtime model aligned before applying migrations.
            var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot?.Model;
            Assert.NotNull(snapshot);
            if (snapshot is IMutableModel mutableSnapshot)
                snapshot = mutableSnapshot.FinalizeModel();
            snapshot = db.GetService<IModelRuntimeInitializer>().Initialize(snapshot);
            var designTimeModel = db.GetService<IDesignTimeModel>().Model;
            var modelDifferences = db.GetService<IMigrationsModelDiffer>().GetDifferences(
                snapshot.GetRelationalModel(),
                designTimeModel.GetRelationalModel());
            var operationDetails = modelDifferences.Select(operation =>
            {
                var propertyNames = new[] { "Name", "Table", "Schema", "PrincipalTable", "ColumnType", "IsNullable", "IsUnique", "Columns" };
                var values = propertyNames.Select(name =>
                {
                    var property = operation.GetType().GetProperty(name);
                    var value = property?.GetValue(operation);
                    return value switch
                    {
                        string text => $"{name}={text}",
                        bool flag => $"{name}={flag}",
                        IEnumerable<string> items => $"{name}={string.Join("|", items)}",
                        _ => null
                    };
                }).Where(value => value is not null);
                return $"{operation.GetType().Name}({string.Join(", ", values)})";
            }).ToArray();

            Assert.True(
                modelDifferences.Count == 0,
                $"AppDbContext has pending migration operations: {string.Join("; ", operationDetails)}");

            // Apply every migration from the repository, not EnsureCreated.
            await db.Database.MigrateAsync();
            var applied = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
            Assert.Contains(LatestMigration, applied);
            Assert.True(await HasExpectedDestinationBranchIndexAsync(db),
                "DestinationBranchId index must be non-unique, unfiltered, nonclustered, and a single ascending key.");

            // Replay the exact Up SQL against the already-correct index. The
            // migration must accept it without attempting a duplicate CREATE.
            var migrationsAssembly = db.GetService<IMigrationsAssembly>();
            var repairMigrationType = migrationsAssembly.Migrations[LatestMigration];
            var repairMigration = migrationsAssembly.CreateMigration(
                repairMigrationType, db.Database.ProviderName!);
            var repairSql = Assert.Single(repairMigration.UpOperations.OfType<SqlOperation>()).Sql;
            await db.Database.ExecuteSqlRawAsync(repairSql);
            Assert.True(await HasExpectedDestinationBranchIndexAsync(db),
                "Reapplying the migration SQL must preserve the expected index definition.");

            var schemaObjects = await ReadSchemaObjectsAsync(db);
            Assert.Contains("InventoryLots", schemaObjects);
            Assert.Contains("ProducerSupplyOffers", schemaObjects);
            Assert.Contains("OrderLotAllocations", schemaObjects);
            Assert.Contains("SupplierPurchaseOrderReceipts", schemaObjects);
            Assert.Contains("SupplierPurchaseOrderEtaRevisions", schemaObjects);
            Assert.Contains("ProducerSupplyOfferBranchCoverages", schemaObjects);

            // Exercise rollback of the last migration and a clean re-apply.
            await db.Database.MigrateAsync(PreviousMigration);
            schemaObjects = await ReadSchemaObjectsAsync(db);
            Assert.Contains("OrderLotAllocations", schemaObjects);
            Assert.Contains("SupplierPurchaseOrderReceipts", schemaObjects);
            Assert.Contains("SupplierPurchaseOrderEtaRevisions", schemaObjects);
            Assert.Contains("ProducerSupplyOfferBranchCoverages", schemaObjects);
            Assert.False(await HasExpectedDestinationBranchIndexAsync(db),
                "Rolling back the repair migration must remove only its destination-branch index.");

            await db.Database.MigrateAsync();
            Assert.True(await HasExpectedDestinationBranchIndexAsync(db),
                "DestinationBranchId index must be restored after migration re-application.");
            schemaObjects = await ReadSchemaObjectsAsync(db);
            Assert.Contains("OrderLotAllocations", schemaObjects);
            Assert.Contains("SupplierPurchaseOrderReceipts", schemaObjects);
            Assert.Contains("SupplierPurchaseOrderEtaRevisions", schemaObjects);
            Assert.Contains("ProducerSupplyOfferBranchCoverages", schemaObjects);

            // The test database is disposable. Disable only FK checks for the
            // deliberately synthetic Business/Branch/Product/User identifiers;
            // order, order-item, lot and allocation records are still persisted
            // through the real EF Core model and SQL Server provider.
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE [dbo].[Orders] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[BranchInventories] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[InventoryLots] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[OrderLotAllocations] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[SupplierPurchaseOrders] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[SupplierPurchaseOrderReceipts] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[SupplierPurchaseOrderEtaRevisions] NOCHECK CONSTRAINT ALL;");

            var now = DateTime.UtcNow;
            var today = DateOnly.FromDateTime(now);
            var branchId = BranchId.New();
            var productId = ProductId.New();

            // Persist an immutable supplier receipt and prove the SQL unique
            // index rejects a second receipt using the same order-scoped key.
            var supplierOrder = SupplierPurchaseOrder.Submit(
                BusinessId.New(), branchId, BusinessId.New(), Guid.NewGuid(), Guid.NewGuid(),
                productId, orderedUnits: 5, unitPrice: 8m, currency: "TRY",
                commissionRate: 2m, nowUtc: now, leadTimeDays: 5);
            supplierOrder.Accept(now.AddSeconds(1));
            var firstCommittedEta = now.AddDays(3);
            var firstEtaRevisionNumber = supplierOrder.UpdateSupplierCommittedArrival(
                firstCommittedEta, now.AddSeconds(2));
            var firstEtaRevision = SupplierPurchaseOrderEtaRevision.Record(
                supplierOrder.Id, firstEtaRevisionNumber, null, firstCommittedEta,
                UserId.New(), "Initial supplier commitment", now.AddSeconds(2));
            var revisedCommittedEta = now.AddDays(4);
            var secondEtaRevisionNumber = supplierOrder.UpdateSupplierCommittedArrival(
                revisedCommittedEta, now.AddSeconds(3));
            var secondEtaRevision = SupplierPurchaseOrderEtaRevision.Record(
                supplierOrder.Id, secondEtaRevisionNumber, firstCommittedEta, revisedCommittedEta,
                UserId.New(), "Carrier delay", now.AddSeconds(3));
            supplierOrder.RecordReceipt(2, now.AddSeconds(4));
            var supplierLot = InventoryLot.Receive(
                branchId, productId, null, $"SUPPLIER-{Guid.NewGuid():N}",
                now.AddSeconds(2), today.AddDays(20), 2, "Refrigerated", 8m, "TRY");
            db.SupplierPurchaseOrders.Add(supplierOrder);
            db.SupplierPurchaseOrderEtaRevisions.AddRange(firstEtaRevision, secondEtaRevision);
            db.InventoryLots.Add(supplierLot);
            db.SupplierPurchaseOrderReceipts.Add(SupplierPurchaseOrderReceipt.Record(
                supplierOrder.Id, supplierLot.Id, "sql-receipt-retry-001",
                2, supplierLot.LotCode, supplierLot.ExpiryDate, supplierLot.StorageCondition,
                now.AddSeconds(2)));
            await db.SaveChangesAsync();

            db.ChangeTracker.Clear();
            var persistedReceipt = await db.SupplierPurchaseOrderReceipts.SingleAsync(x =>
                x.SupplierPurchaseOrderId == supplierOrder.Id &&
                x.IdempotencyKey == "sql-receipt-retry-001");
            Assert.Equal(2, persistedReceipt.Quantity);
            Assert.Equal(supplierLot.Id, persistedReceipt.InventoryLotId);
            var persistedEtaRevisions = await db.SupplierPurchaseOrderEtaRevisions
                .Where(x => x.SupplierPurchaseOrderId == supplierOrder.Id)
                .OrderBy(x => x.RevisionNumber)
                .ToListAsync();
            Assert.Equal(2, persistedEtaRevisions.Count);
            Assert.Null(persistedEtaRevisions[0].PreviousCommittedArrivalAtUtc);
            Assert.Equal(firstCommittedEta, persistedEtaRevisions[0].CommittedArrivalAtUtc);
            Assert.Equal(firstCommittedEta, persistedEtaRevisions[1].PreviousCommittedArrivalAtUtc);
            Assert.Equal(revisedCommittedEta, persistedEtaRevisions[1].CommittedArrivalAtUtc);

            await using (var duplicateDb = new AppDbContext(options))
            {
                duplicateDb.SupplierPurchaseOrderReceipts.Add(SupplierPurchaseOrderReceipt.Record(
                    supplierOrder.Id, Guid.NewGuid(), "sql-receipt-retry-001",
                    2, supplierLot.LotCode, supplierLot.ExpiryDate, supplierLot.StorageCondition,
                    now.AddSeconds(3)));
                await Assert.ThrowsAsync<DbUpdateException>(() => duplicateDb.SaveChangesAsync());
            }

            var earlyLot = InventoryLot.Receive(
                branchId, productId, null, $"EARLY-{Guid.NewGuid():N}",
                now, today.AddDays(3), 3, "Refrigerated");
            var laterLot = InventoryLot.Receive(
                branchId, productId, null, $"LATE-{Guid.NewGuid():N}",
                now, today.AddDays(12), 7, "Refrigerated");
            earlyLot.VerifyStorage("Checked at receipt", now.AddSeconds(1));
            laterLot.VerifyStorage("Checked at receipt", now.AddSeconds(1));

            var address = DeliveryAddress.Create(
                "Integration Test Customer", "+905000000000",
                "Test address", "Batman", "Merkez", "72000",
                "Test", "Test Street", "1", "1", null, null);
            Assert.True(address.IsSuccess);

            var orderResult = Order.Create(
                UserId.New(), BusinessId.New(), branchId, address.Value!, 0m);
            Assert.True(orderResult.IsSuccess);
            var order = orderResult.Value!;

            var originalUnitPrice = Money.Create(10m, Currency.TRY);
            var unitPrice = Money.Create(10m, Currency.TRY);
            Assert.True(order.AddItem(
                productId, "Integration Test Product",
                originalUnitPrice, Money.Zero(Currency.TRY), unitPrice, 4).IsSuccess);

            var branchInventory = BranchInventory.Create(branchId, productId, null, 10);
            db.Orders.Add(order);
            db.BranchInventories.Add(branchInventory);
            db.InventoryLots.AddRange(earlyLot, laterLot);
            await db.SaveChangesAsync();

            // Run the same FEFO allocator used by normal and subscription orders.
            var requirements = new[]
            {
                new InventoryStockRequirement(productId, null, 4)
            };
            var allocated = InventoryLotOrderAllocator.Allocate(
                order, branchId, requirements,
                new[] { branchInventory }, new[] { earlyLot, laterLot },
                db, today, now.AddSeconds(2));
            Assert.True(allocated);

            // The order handlers decrement the aggregate branch quantity after
            // the lot allocator has consumed the tracked lot quantities.
            branchInventory.DecreaseStock(4);
            await db.SaveChangesAsync();

            db.ChangeTracker.Clear();
            var persistedEarly = await db.InventoryLots.SingleAsync(x => x.Id == earlyLot.Id);
            var persistedLater = await db.InventoryLots.SingleAsync(x => x.Id == laterLot.Id);
            var allocations = await db.OrderLotAllocations
                .Where(x => x.OrderId == order.Id)
                .OrderBy(x => x.LotId)
                .ToListAsync();

            Assert.Equal(0, persistedEarly.QuantityRemaining);
            Assert.Equal(6, persistedLater.QuantityRemaining);
            Assert.Equal(2, allocations.Count);
            Assert.Equal(4, allocations.Sum(x => x.Quantity));

            var persistedOrder = await db.Orders.SingleAsync(x => x.Id == order.Id);
            var releaseService = new OrderStockReleaseService(db, new UnitOfWork(db));
            var releaseResult = await releaseService.ReleaseAsync(persistedOrder);

            Assert.True(releaseResult.IsSuccess);
            var repeatedRelease = await releaseService.ReleaseAsync(persistedOrder);
            Assert.True(repeatedRelease.IsSuccess);

            db.ChangeTracker.Clear();
            var restoredOrder = await db.Orders.SingleAsync(x => x.Id == order.Id);
            var restoredInventory = await db.BranchInventories.SingleAsync(x =>
                x.BranchId == branchId && x.ProductId == productId);
            var restoredEarly = await db.InventoryLots.SingleAsync(x => x.Id == earlyLot.Id);
            var restoredLater = await db.InventoryLots.SingleAsync(x => x.Id == laterLot.Id);
            var restoredAllocations = await db.OrderLotAllocations
                .Where(x => x.OrderId == order.Id)
                .ToListAsync();

            Assert.Equal(OrderStatus.Cancelled, restoredOrder.Status);
            Assert.True(restoredOrder.StockReleased);
            Assert.Equal(10, restoredInventory.Quantity);
            Assert.Equal(3, restoredEarly.QuantityRemaining);
            Assert.Equal(7, restoredLater.QuantityRemaining);
            Assert.All(restoredAllocations, x => Assert.NotNull(x.RestoredAtUtc));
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
            "('InventoryLots', 'ProducerSupplyOffers', 'OrderLotAllocations', 'SupplierPurchaseOrderReceipts', 'SupplierPurchaseOrderEtaRevisions', 'ProducerSupplyOfferBranchCoverages');";

        if (command.Connection!.State != System.Data.ConnectionState.Open)
            await command.Connection.OpenAsync();

        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            names.Add(reader.GetString(0));

        return names;
    }


    private static async Task<bool> HasExpectedDestinationBranchIndexAsync(AppDbContext db)
    {
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = """
            SELECT CASE WHEN EXISTS (
                SELECT 1
                FROM sys.indexes AS i
                WHERE i.[object_id] = OBJECT_ID(N'[dbo].[SupplierPurchaseOrders]')
                  AND i.[name] = N'IX_SupplierPurchaseOrders_DestinationBranchId'
                  AND i.[type] = 2
                  AND i.[is_unique] = 0
                  AND i.[has_filter] = 0
                  AND i.[is_disabled] = 0
                  AND (
                      SELECT COUNT(*)
                      FROM sys.index_columns AS all_ic
                      WHERE all_ic.[object_id] = i.[object_id]
                        AND all_ic.[index_id] = i.[index_id]
                  ) = 1
                  AND EXISTS (
                      SELECT 1
                      FROM sys.index_columns AS ic
                      INNER JOIN sys.columns AS c
                          ON c.[object_id] = ic.[object_id]
                         AND c.[column_id] = ic.[column_id]
                      WHERE ic.[object_id] = i.[object_id]
                        AND ic.[index_id] = i.[index_id]
                        AND ic.[key_ordinal] = 1
                        AND ic.[is_included_column] = 0
                        AND ic.[is_descending_key] = 0
                        AND c.[name] = N'DestinationBranchId'
                  )
            ) THEN 1 ELSE 0 END;
            """;

        if (command.Connection!.State != System.Data.ConnectionState.Open)
            await command.Connection.OpenAsync();

        var result = await command.ExecuteScalarAsync();
        return Convert.ToInt32(result) == 1;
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
