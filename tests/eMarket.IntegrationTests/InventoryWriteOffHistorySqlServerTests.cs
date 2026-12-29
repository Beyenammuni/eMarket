using eMarket.Domain.Businesses;
using eMarket.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace eMarket.IntegrationTests;

public sealed class InventoryWriteOffHistorySqlServerTests
{
    [Fact]
    public async Task Branch_filter_matches_structured_branch_field_not_branch_id_in_note()
    {
        var configuredConnection = Environment.GetEnvironmentVariable("EMARKET_TEST_SQLSERVER");
        Assert.False(string.IsNullOrWhiteSpace(configuredConnection),
            "EMARKET_TEST_SQLSERVER must point to a disposable SQL Server test instance.");

        var masterBuilder = new SqlConnectionStringBuilder(configuredConnection)
        {
            InitialCatalog = "master",
            ConnectTimeout = 30
        };
        var databaseName = $"WriteOffHistory_{Guid.NewGuid():N}";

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
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE [dbo].[BusinessActivityLogs] NOCHECK CONSTRAINT ALL;");

            var businessId = Guid.NewGuid();
            var selectedBranchId = Guid.NewGuid();
            var otherBranchId = Guid.NewGuid();
            var actorId = Guid.NewGuid();
            var selectedDescription =
                $"requestId={Guid.NewGuid():D}; lotId={Guid.NewGuid():D}; branchId={selectedBranchId:D}; productId={Guid.NewGuid():D}; variantId=none; quantity=1; reason=Expired; note=normal";
            var otherDescription =
                $"requestId={Guid.NewGuid():D}; lotId={Guid.NewGuid():D}; branchId={otherBranchId:D}; productId={Guid.NewGuid():D}; variantId=none; quantity=1; reason=Expired; note=mentions branchId={selectedBranchId:D}";

            await db.Database.ExecuteSqlInterpolatedAsync($@"
INSERT INTO [dbo].[BusinessActivityLogs]
    ([Id], [BusinessId], [ActorUserId], [TargetUserId], [Action], [Description], [CreatedAt])
VALUES
    ({Guid.NewGuid()}, {businessId}, {actorId}, NULL, N'InventoryLotWrittenOff',
     {selectedDescription}, {DateTime.UtcNow}),
    ({Guid.NewGuid()}, {businessId}, {actorId}, NULL, N'InventoryLotWrittenOff',
     {otherDescription}, {DateTime.UtcNow});");

            var records = await db.BusinessActivityLogs.AsNoTracking()
                .Where(x => x.BusinessId == BusinessId.Create(businessId) &&
                            x.Action == "InventoryLotWrittenOff" &&
                            EF.Functions.Like(
                                x.Description,
                                $"requestId=%; lotId=%; branchId={selectedBranchId:D};%"))
                .ToListAsync();

            var record = Assert.Single(records);
            Assert.Equal(selectedDescription, record.Description);
            Assert.DoesNotContain(records, entry =>
                string.Equals(entry.Description, otherDescription, StringComparison.Ordinal));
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
