using eMarket.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace eMarket.IntegrationTests;

public sealed class MerchantRetailEvidenceSqlServerMigrationTests
{
    [Fact]
    public async Task Migration_creates_all_merchant_retail_evidence_tables_on_sql_server()
    {
        var configuredConnection = Environment.GetEnvironmentVariable("EMARKET_TEST_SQLSERVER");
        Assert.False(string.IsNullOrWhiteSpace(configuredConnection),
            "EMARKET_TEST_SQLSERVER must point to a disposable SQL Server test instance.");

        var masterBuilder = new SqlConnectionStringBuilder(configuredConnection)
        {
            InitialCatalog = "master",
            ConnectTimeout = 30
        };
        var databaseName = $"MerchantRetailEvidence_{Guid.NewGuid():N}";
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

            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.Equal(0, await db.MerchantDailyCloseouts.CountAsync());
            Assert.Equal(0, await db.MerchantDailySalesObservations.CountAsync());
            Assert.Equal(0, await db.MerchantInventoryAvailabilityObservations.CountAsync());
            Assert.Equal(0, await db.MerchantUnfulfilledDemandEvents.CountAsync());

            // Force SQL Server to resolve the complete persisted column shape.
            await db.Database.ExecuteSqlRawAsync(
                "SELECT TOP (0) [BusinessId], [BranchId], [BusinessDate], [TimeZoneId], [ReconciliationStatus] FROM [MerchantDailyCloseouts]; " +
                "SELECT TOP (0) [ProductId], [VariantId], [BusinessDate], [UnitsSold], [ReturnedUnits], [IsComplete], [IsExplicitZeroSales] FROM [MerchantDailySalesObservations]; " +
                "SELECT TOP (0) [ProductId], [VariantId], [CapturedAtUtc], [OnHandUnits], [ReservedUnits], [UnavailableUnits], [SellableUnits] FROM [MerchantInventoryAvailabilityObservations]; " +
                "SELECT TOP (0) [ProductId], [VariantId], [OccurredAtUtc], [RequestedUnits], [FulfilledUnits], [UnavailableUnits] FROM [MerchantUnfulfilledDemandEvents];");
        }
        finally
        {
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await OpenWithRetryAsync(master);
            await using var drop = master.CreateCommand();
            drop.CommandText = $"ALTER DATABASE {quotedDatabaseName} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {quotedDatabaseName};";
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static async Task OpenWithRetryAsync(SqlConnection connection)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await connection.OpenAsync();
                return;
            }
            catch (SqlException) when (attempt < 20)
            {
                await Task.Delay(TimeSpan.FromSeconds(3));
            }
        }
    }
}
