using System.Text.RegularExpressions;
using eMarket.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.IntegrationTests;

public sealed class SafeCategoryBusinessMigrationTests
{
    private const string Before = "20260914204658_AddIyzicoMerchantFields";
    private const string Repair = "20260919221045_AddBusinessAndParentToCategories";

    // All identifiers are synthetic test records, never runtime ownership defaults.
    private const string BusinessA = "10000000-0000-0000-0000-000000000001";
    private const string BusinessB = "10000000-0000-0000-0000-000000000002";
    private const string CategoryA = "20000000-0000-0000-0000-000000000001";
    private const string CategoryChild = "20000000-0000-0000-0000-000000000002";
    private const string CategoryB = "20000000-0000-0000-0000-000000000003";
    private const string ProductA = "30000000-0000-0000-0000-000000000001";
    private const string ProductA2 = "30000000-0000-0000-0000-000000000002";
    private const string ProductChild = "30000000-0000-0000-0000-000000000003";
    private const string ProductB = "30000000-0000-0000-0000-000000000004";
    private const string User = "40000000-0000-0000-0000-000000000001";
    private const string SubscriptionA = "50000000-0000-0000-0000-000000000001";
    private const string ItemA = "60000000-0000-0000-0000-000000000001";
    private const string ItemChild = "60000000-0000-0000-0000-000000000002";
    private const string DetachedItem = "60000000-0000-0000-0000-000000000003";

    [Fact]
    public Task FreshDatabaseAppliesAllMigrations() => WithDatabaseAsync(async db =>
    {
        await MigrateWithDiagnosticsAsync(db);
        await AssertLatestAsync(db);
        await AssertSchemaAsync(db);
        Assert.Empty(await LegacyRowsAsync(db));
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task PopulatedLegacyDatabasePreservesRowsAndOwnershipThroughLatest(bool useScript)
        => WithDatabaseAsync(async db =>
    {
        await MigrateWithDiagnosticsAsync(db, Before);
        await SeedAsync(db);
        await AssertSeedOwnershipAsync(db);
        var original = await LegacyRowsAsync(db);
        Assert.Equal(10, original.Length); // 3 categories, 4 products, 3 items.

        await ApplyRepairAsync(db, useScript);
        Assert.Equal(original, await LegacyRowsAsync(db));
        await AssertSchemaAsync(db);
        Assert.Equal(
            new[] { $"{CategoryA}|{BusinessA}|NULL", $"{CategoryChild}|{BusinessA}|NULL", $"{CategoryB}|{BusinessB}|NULL" },
            await RowsAsync(db, "SELECT [Id], [BusinessId], [ParentCategoryId] FROM [dbo].[Categories] ORDER BY [Id]"));

        // There was no parent column in the pre-migration schema. New relationships must
        // be valid and survive both a re-executed idempotent script and later migrations.
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE [dbo].[Categories] SET [ParentCategoryId] = {0} WHERE [Id] = {1}",
            Guid.Parse(CategoryA), Guid.Parse(CategoryChild));

        var missingParent = await Assert.ThrowsAsync<SqlException>(() => db.Database.ExecuteSqlRawAsync(
            "UPDATE [dbo].[Categories] SET [ParentCategoryId] = {0} WHERE [Id] = {1}",
            Guid.NewGuid(), Guid.Parse(CategoryChild)));
        Assert.Equal(547, missingParent.Number);

        var ownership = await RowsAsync(db,
            "SELECT [Id], [BusinessId], [ParentCategoryId] FROM [dbo].[Categories] ORDER BY [Id]");
        Assert.Contains($"{CategoryChild}|{BusinessA}|{CategoryA}", ownership);

        // Exercise the actual EF idempotent script, including history guards, even
        // when the initial upgrade used MigrateAsync (simulates an already-applied ID).
        await ApplyRepairAsync(db, useScript: true);
        Assert.Equal(original, await LegacyRowsAsync(db));
        Assert.Equal(ownership, await RowsAsync(db,
            "SELECT [Id], [BusinessId], [ParentCategoryId] FROM [dbo].[Categories] ORDER BY [Id]"));

        await MigrateWithDiagnosticsAsync(db);
        await AssertLatestAsync(db);
        await AssertSchemaAsync(db);
        Assert.Equal(original, await LegacyRowsAsync(db));
        Assert.Equal(ownership, await RowsAsync(db,
            "SELECT [Id], [BusinessId], [ParentCategoryId] FROM [dbo].[Categories] ORDER BY [Id]"));
    });

    [Theory]
    [InlineData("shared category", 51054, true)]
    [InlineData("category without products", 51054, false)]
    [InlineData("zero product owner", 51052, true)]
    [InlineData("missing product owner", 51052, false)]
    [InlineData("conflicting subscription", 51053, true)]
    [InlineData("orphan subscription item", 51053, false)]
    public Task UnverifiedOwnershipFailsWithoutSchemaHistoryOrDataLoss(
        string scenario, int errorNumber, bool useScript) => WithDatabaseAsync(async db =>
    {
        await MigrateWithDiagnosticsAsync(db, Before);
        await SeedAsync(db);
        await AssertSeedOwnershipAsync(db);

        // Parameterized updates deliberately isolate the particular legacy fault.
        switch (scenario)
        {
            case "shared category":
                await db.Database.ExecuteSqlRawAsync(
                    "UPDATE [dbo].[Products] SET [BusinessId] = {0} WHERE [Id] = {1}",
                    Guid.Parse(BusinessB), Guid.Parse(ProductA2));
                break;
            case "category without products":
                await db.Database.ExecuteSqlRawAsync(
                    "INSERT INTO [dbo].[Categories] ([Id], [Name], [Status], [CreatedAt]) VALUES ({0}, N'Unmapped', N'Active', SYSUTCDATETIME())",
                    Guid.NewGuid());
                break;
            case "zero product owner":
            case "missing product owner":
                await db.Database.ExecuteSqlRawAsync(
                    "UPDATE [dbo].[Products] SET [BusinessId] = {0} WHERE [Id] = {1}",
                    scenario == "zero product owner" ? Guid.Empty : Guid.NewGuid(), Guid.Parse(ProductA2));
                break;
            case "conflicting subscription":
                await db.Database.ExecuteSqlRawAsync(
                    "UPDATE [dbo].[Subscriptions] SET [BusinessId] = {0} WHERE [Id] = {1}",
                    Guid.Parse(BusinessB), Guid.Parse(SubscriptionA));
                break;
            case "orphan subscription item":
                // Simulate pre-existing corruption with an untrusted FK in this disposable DB only.
                await db.Database.ExecuteSqlRawAsync(
                    "ALTER TABLE [dbo].[SubscriptionItems] NOCHECK CONSTRAINT [FK_SubscriptionItems_Products_ProductId]");
                await db.Database.ExecuteSqlRawAsync(
                    "UPDATE [dbo].[SubscriptionItems] SET [ProductId] = {0} WHERE [Id] = {1}",
                    Guid.NewGuid(), Guid.Parse(ItemA));
                break;
            default:
                throw new InvalidOperationException("Unknown test scenario.");
        }

        var original = await LegacyRowsAsync(db);
        var history = (await db.Database.GetAppliedMigrationsAsync()).ToArray();
        var error = await Assert.ThrowsAsync<SqlException>(() => ApplyRepairAsync(db, useScript));
        Assert.Equal(errorNumber, error.Number);
        Assert.Equal(history, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
        Assert.DoesNotContain(Repair, history);
        Assert.Empty(await RowsAsync(db, """
            SELECT [name] FROM sys.columns
            WHERE [object_id] = OBJECT_ID(N'dbo.Categories')
              AND [name] IN (N'BusinessId', N'ParentCategoryId')
            """));
        Assert.Equal(original, await LegacyRowsAsync(db));
    });

    [Fact]
    public Task FailureAfterBackfillRollsBackDdlDataAndHistory() => WithDatabaseAsync(async db =>
    {
        await MigrateWithDiagnosticsAsync(db, Before);
        await SeedAsync(db);
        await AssertSeedOwnershipAsync(db);
        var original = await LegacyRowsAsync(db);
        var history = (await db.Database.GetAppliedMigrationsAsync()).ToArray();

        // Force CREATE INDEX to fail *after* ALTER TABLE and the ownership backfill.
        // The pre-existing index is test-only schema drift, not part of the repair.
        await db.Database.ExecuteSqlRawAsync(
            "CREATE INDEX [IX_Categories_ParentCategoryId] ON [dbo].[Categories] ([Name])");
        var error = await Assert.ThrowsAsync<SqlException>(() => ApplyRepairAsync(db, useScript: true));
        Assert.Equal(1913, error.Number);

        Assert.Equal(original, await LegacyRowsAsync(db));
        Assert.Equal(history, (await db.Database.GetAppliedMigrationsAsync()).ToArray());
        Assert.Empty(await RowsAsync(db, """
            SELECT [name] FROM sys.columns
            WHERE [object_id] = OBJECT_ID(N'dbo.Categories')
              AND [name] IN (N'BusinessId', N'ParentCategoryId')
            """));
        Assert.Equal(new[] { "Name" }, await RowsAsync(db, """
            SELECT c.[name] FROM sys.indexes AS i
            JOIN sys.index_columns AS ic ON ic.[object_id] = i.[object_id] AND ic.[index_id] = i.[index_id]
            JOIN sys.columns AS c ON c.[object_id] = ic.[object_id] AND c.[column_id] = ic.[column_id]
            WHERE i.[object_id] = OBJECT_ID(N'dbo.Categories')
              AND i.[name] = N'IX_Categories_ParentCategoryId' AND ic.[key_ordinal] = 1
            """));
    });

    private static async Task ApplyRepairAsync(AppDbContext db, bool useScript)
    {
        if (!useScript)
        {
            await MigrateWithDiagnosticsAsync(db, Repair);
            return;
        }

        var script = db.GetService<IMigrator>().GenerateScript(Before, Repair, MigrationsSqlGenerationOptions.Idempotent);
        // SQLCMD-style GO batch boundaries only, on one connection. Do not split SQL
        // statements or swallow errors; disposing on the first failure rolls back.
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync();
        foreach (var batch in Regex.Split(script, @"^[ \t]*GO[ \t]*\r?$", RegexOptions.Multiline | RegexOptions.IgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(batch))
                continue;
            await using var command = connection.CreateCommand();
            command.CommandText = batch;
            command.CommandTimeout = 180;
            await command.ExecuteNonQueryAsync();
        }
    }

    private static async Task MigrateWithDiagnosticsAsync(AppDbContext db, string? targetMigration = null)
    {
        var migrations = db.Database.GetMigrations().ToArray();
        if (targetMigration is not null && !migrations.Contains(targetMigration, StringComparer.Ordinal))
            throw new InvalidOperationException($"Target migration '{targetMigration}' was not found.");

        // Never migrate to an already-applied earlier migration: doing so would
        // downgrade the disposable database and replay migrations over seeded data.
        var applied = (await db.Database.GetAppliedMigrationsAsync()).ToHashSet(StringComparer.Ordinal);
        var pending = migrations.Where(migration => !applied.Contains(migration));
        foreach (var migration in pending)
        {
            try
            {
                await db.Database.MigrateAsync(migration);
            }
            catch (SqlException exception)
            {
                // Keep the original SqlException type so tests can assert the SQL error
                // number while CI logs still identify the exact migration that failed.
                Console.Error.WriteLine(
                    $"Migration '{migration}' failed with SQL error {exception.Number} at line {exception.LineNumber}: {exception.Message}");
                throw;
            }

            if (string.Equals(migration, targetMigration, StringComparison.Ordinal))
                return;
        }

        if (targetMigration is not null
            && !(await db.Database.GetAppliedMigrationsAsync()).Contains(targetMigration, StringComparer.Ordinal))
            throw new InvalidOperationException($"Target migration '{targetMigration}' was not applied.");
    }

    private static async Task AssertLatestAsync(AppDbContext db)
    {
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(db.Database.GetMigrations().ToArray(), (await db.Database.GetAppliedMigrationsAsync()).ToArray());
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
    }

    private static async Task AssertSchemaAsync(AppDbContext db)
    {
        Assert.Equal(new[] { "BusinessId|0", "ParentCategoryId|1" }, await RowsAsync(db, """
            SELECT [name], CONVERT(int, [is_nullable])
            FROM sys.columns
            WHERE [object_id] = OBJECT_ID(N'dbo.Categories')
              AND [name] IN (N'BusinessId', N'ParentCategoryId')
              AND TYPE_NAME([user_type_id]) = N'uniqueidentifier' AND [default_object_id] = 0
            ORDER BY [name]
            """));
        Assert.Equal(new[] { "ParentCategoryId|1" }, await RowsAsync(db, """
            SELECT c.[name], ic.[key_ordinal]
            FROM sys.indexes AS i
            INNER JOIN sys.index_columns AS ic ON ic.[object_id] = i.[object_id] AND ic.[index_id] = i.[index_id]
            INNER JOIN sys.columns AS c ON c.[object_id] = ic.[object_id] AND c.[column_id] = ic.[column_id]
            WHERE i.[object_id] = OBJECT_ID(N'dbo.Categories')
              AND i.[name] = N'IX_Categories_ParentCategoryId' AND i.[is_disabled] = 0 AND ic.[key_ordinal] > 0
            """));
        Assert.Equal(new[] {
            "FK_Categories_Categories_ParentCategoryId", "FK_Products_Categories_CategoryId",
            "FK_SubscriptionItems_Products_ProductId", "FK_SubscriptionItems_Subscriptions_SubscriptionId"
        }, await RowsAsync(db, """
            SELECT [name] FROM sys.foreign_keys
            WHERE [name] IN (N'FK_Categories_Categories_ParentCategoryId', N'FK_Products_Categories_CategoryId',
                            N'FK_SubscriptionItems_Products_ProductId', N'FK_SubscriptionItems_Subscriptions_SubscriptionId')
              AND [is_disabled] = 0 AND [is_not_trusted] = 0
            ORDER BY [name]
            """));
    }

    private static Task<string[]> LegacyRowsAsync(AppDbContext db) => RowsAsync(db, """
        SELECT CONCAT(N'C|', [Id], N'|', [Name], N'|', [Status], N'|', CONVERT(nvarchar(33), [CreatedAt], 126)) AS [Value]
        FROM [dbo].[Categories]
        UNION ALL
        SELECT CONCAT(N'P|', [Id], N'|', [CategoryId], N'|', [BusinessId], N'|', [Name], N'|', [Description], N'|',
                      [Sku], N'|', [Price], N'|', [Currency], N'|', [StockQuantity], N'|', [Status], N'|', [IsDeleted])
        FROM [dbo].[Products]
        UNION ALL
        SELECT CONCAT(N'S|', [Id], N'|', [ProductId], N'|', COALESCE(CONVERT(nvarchar(36), [SubscriptionId]), N'NULL'), N'|', [Quantity])
        FROM [dbo].[SubscriptionItems]
        ORDER BY [Value]
        """);

    private static async Task<string[]> RowsAsync(AppDbContext db, string sql)
    {
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync();
        var result = new List<string>();
        while (await reader.ReadAsync())
            result.Add(string.Join("|", Enumerable.Range(0, reader.FieldCount)
                .Select(i => reader.IsDBNull(i) ? "NULL" : reader.GetValue(i).ToString())));
        return result.ToArray();
    }

    private static async Task AssertSeedOwnershipAsync(AppDbContext db)
    {
        var invalid = await RowsAsync(db, """
            SELECT CONCAT(
                CONVERT(nvarchar(36), p.[Id]), N'|',
                CONVERT(nvarchar(36), p.[BusinessId]), N'|',
                COALESCE(CONVERT(nvarchar(36), b.[Id]), N'MISSING_BUSINESS'), N'|',
                COALESCE(CONVERT(nvarchar(36), c.[Id]), N'MISSING_CATEGORY'))
            FROM [dbo].[Products] AS p
            LEFT JOIN [dbo].[Businesses] AS b ON b.[Id] = p.[BusinessId]
            LEFT JOIN [dbo].[Categories] AS c ON c.[Id] = p.[CategoryId]
            WHERE p.[BusinessId] = '00000000-0000-0000-0000-000000000000'
               OR b.[Id] IS NULL OR c.[Id] IS NULL
            ORDER BY p.[Id]
            """);
        Assert.True(invalid.Length == 0,
            "Test seed produced products with invalid ownership: " + string.Join("; ", invalid));
    }

    private static Task SeedAsync(AppDbContext db) => db.Database.ExecuteSqlInterpolatedAsync($"""
        INSERT INTO [dbo].[Businesses] ([Id], [Name], [Type], [Status], [CreatedAt]) VALUES
            ({Guid.Parse(BusinessA)}, N'Shop A', 1, N'Active', SYSUTCDATETIME()),
            ({Guid.Parse(BusinessB)}, N'Shop B', 1, N'Active', SYSUTCDATETIME());
        INSERT INTO [dbo].[Categories] ([Id], [Name], [Status], [CreatedAt]) VALUES
            ({Guid.Parse(CategoryA)}, N'Category A', N'Active', SYSUTCDATETIME()),
            ({Guid.Parse(CategoryChild)}, N'Category Child', N'Active', SYSUTCDATETIME()),
            ({Guid.Parse(CategoryB)}, N'Category B', N'Active', SYSUTCDATETIME());
        INSERT INTO [dbo].[Products]
            ([Id], [CategoryId], [BusinessId], [Name], [Description], [Price], [Currency], [Sku], [Status], [StockQuantity], [CreatedAt]) VALUES
            ({Guid.Parse(ProductA)}, {Guid.Parse(CategoryA)}, {Guid.Parse(BusinessA)}, N'Product A', N'Desc A', 3.5, 0, N'A', 1, 7, SYSUTCDATETIME()),
            ({Guid.Parse(ProductA2)}, {Guid.Parse(CategoryA)}, {Guid.Parse(BusinessA)}, N'Product A2', N'Desc A2', 4.5, 0, N'A2', 1, 9, SYSUTCDATETIME()),
            ({Guid.Parse(ProductChild)}, {Guid.Parse(CategoryChild)}, {Guid.Parse(BusinessA)}, N'Child product', N'Desc C', 2, 0, N'C', 1, 5, SYSUTCDATETIME()),
            ({Guid.Parse(ProductB)}, {Guid.Parse(CategoryB)}, {Guid.Parse(BusinessB)}, N'Product B', N'Desc B', 6, 0, N'B', 1, 8, SYSUTCDATETIME());
        INSERT INTO [dbo].[Users] ([Id], [FirstName], [LastName], [Email], [PhoneNumber], [Status], [EmailVerified], [CreatedAt], [Username]) VALUES
            ({Guid.Parse(User)}, N'Test', N'Customer', N'category-test@example.invalid', N'000', 1, 0, SYSUTCDATETIME(), N'category-test');
        INSERT INTO [dbo].[Subscriptions] ([Id], [UserId], [BusinessId], [DeliveryDay], [NextDeliveryDate], [CreatedAt], [Status]) VALUES
            ({Guid.Parse(SubscriptionA)}, {Guid.Parse(User)}, {Guid.Parse(BusinessA)}, 1, SYSUTCDATETIME(), SYSUTCDATETIME(), 1);
        INSERT INTO [dbo].[SubscriptionItems] ([Id], [ProductId], [SubscriptionId], [Quantity]) VALUES
            ({Guid.Parse(ItemA)}, {Guid.Parse(ProductA)}, {Guid.Parse(SubscriptionA)}, 2),
            ({Guid.Parse(ItemChild)}, {Guid.Parse(ProductChild)}, {Guid.Parse(SubscriptionA)}, 3),
            ({Guid.Parse(DetachedItem)}, {Guid.Parse(ProductB)}, NULL, 1);
        """);

    private static async Task WithDatabaseAsync(Func<AppDbContext, Task> test)
    {
        var configured = DisposableSqlServer.RequireConnection();
        Assert.False(string.IsNullOrWhiteSpace(configured), "Configure a disposable local SQL Server through EMARKET_TEST_SQLSERVER.");
        var master = new SqlConnectionStringBuilder(configured) { InitialCatalog = "master", Pooling = false };
        // Refuse a remote target even if the environment variable was misconfigured.
        var host = master.DataSource.Replace("tcp:", "", StringComparison.OrdinalIgnoreCase).Split(',')[0];
        Assert.True(host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host == "127.0.0.1",
            "Category migration tests require a disposable loopback SQL Server.");

        var name = $"CategoryMigration_{Guid.NewGuid():N}";
        await using var admin = new SqlConnection(master.ConnectionString);
        await admin.OpenAsync();
        await using (var create = admin.CreateCommand())
        {
            create.CommandText = $"CREATE DATABASE [{name}];";
            await create.ExecuteNonQueryAsync();
        }
        try
        {
            var database = new SqlConnectionStringBuilder(master.ConnectionString) { InitialCatalog = name };
            await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(database.ConnectionString, options => options.CommandTimeout(180)).Options);
            await test(db);
        }
        finally
        {
            await using var drop = admin.CreateCommand();
            drop.CommandText = $"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}];";
            await drop.ExecuteNonQueryAsync();
        }
    }
}
