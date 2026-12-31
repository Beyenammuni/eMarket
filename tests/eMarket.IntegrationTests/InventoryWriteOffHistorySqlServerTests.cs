using eMarket.Domain.Inventory.Entities;
using eMarket.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace eMarket.IntegrationTests;

public sealed class InventoryWriteOffHistorySqlServerTests
{
    [Fact]
    public async Task Branch_filter_uses_structured_branch_id_and_ignores_note_content()
    {
        await WithDatabaseAsync(async db =>
        {
            var businessId = Guid.NewGuid();
            var selectedBranchId = Guid.NewGuid();
            var otherBranchId = Guid.NewGuid();
            var selectedRequestId = Guid.NewGuid();

            db.InventoryWriteOffs.AddRange(
                CreateWriteOff(businessId, selectedRequestId, selectedBranchId,
                    note: "normal note"),
                CreateWriteOff(businessId, Guid.NewGuid(), otherBranchId,
                    note: $"mentions branchId={selectedBranchId:D}"));
            await db.SaveChangesAsync();

            var records = await db.InventoryWriteOffs.AsNoTracking()
                .Where(x => x.BusinessId == businessId && x.BranchId == selectedBranchId)
                .OrderByDescending(x => x.CreatedAtUtc)
                .Take(200)
                .ToListAsync();

            var record = Assert.Single(records);
            Assert.Equal(selectedRequestId, record.RequestId);
            Assert.Equal(selectedBranchId, record.BranchId);
            Assert.DoesNotContain(records, x => x.BranchId == otherBranchId);
        });
    }

    [Fact]
    public async Task Request_id_is_unique_per_business_but_can_be_reused_by_another_business()
    {
        await WithDatabaseAsync(async db =>
        {
            var requestId = Guid.NewGuid();
            var businessId = Guid.NewGuid();

            db.InventoryWriteOffs.Add(CreateWriteOff(
                businessId, requestId, Guid.NewGuid(), note: null));
            await db.SaveChangesAsync();

            db.InventoryWriteOffs.Add(CreateWriteOff(
                businessId, requestId, Guid.NewGuid(), note: "duplicate"));
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());

            db.ChangeTracker.Clear();
            db.InventoryWriteOffs.Add(CreateWriteOff(
                Guid.NewGuid(), requestId, Guid.NewGuid(), note: "different business"));
            await db.SaveChangesAsync();
        });
    }

    private static InventoryWriteOff CreateWriteOff(
        Guid businessId,
        Guid requestId,
        Guid branchId,
        string? note)
        => InventoryWriteOff.Create(
            businessId,
            requestId,
            branchId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            null,
            Guid.NewGuid(),
            quantity: 1,
            reason: 2,
            note,
            DateTime.UtcNow);

    private static async Task WithDatabaseAsync(Func<AppDbContext, Task> test)
    {
        var configuredConnection = Environment.GetEnvironmentVariable("EMARKET_TEST_SQLSERVER");
        Assert.False(string.IsNullOrWhiteSpace(configuredConnection),
            "EMARKET_TEST_SQLSERVER must point to a disposable SQL Server test instance.");

        var masterBuilder = new SqlConnectionStringBuilder(configuredConnection)
        {
            InitialCatalog = "master",
            ConnectTimeout = 30
        };
        var databaseName = $"WriteOffLedger_{Guid.NewGuid():N}";

        await using (var master = new SqlConnection(masterBuilder.ConnectionString))
        {
            await OpenWithRetryAsync(master);
            await using var create = master.CreateCommand();
            create.CommandText = $"CREATE DATABASE [{databaseName}];";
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
            await test(db);
        }
        finally
        {
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await OpenWithRetryAsync(master);
            await using var drop = master.CreateCommand();
            drop.CommandText = $@"
ALTER DATABASE [{databaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
DROP DATABASE [{databaseName}];";
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static async Task OpenWithRetryAsync(SqlConnection connection)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await connection.OpenAsync();
                return;
            }
            catch (SqlException) when (attempt < 5)
            {
                await Task.Delay(TimeSpan.FromSeconds(attempt + 1));
            }
        }
    }
}
