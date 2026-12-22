using eMarket.Application.AI.DecisionEngine;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Businesses.ValueObjects;
using eMarket.Domain.Identity;
using eMarket.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace eMarket.IntegrationTests;

public sealed class MerchantReplenishmentSqlServerQueryTests
{
    [Fact]
    public async Task Planner_executes_branch_sales_inventory_and_inbound_queries_on_sql_server()
    {
        var configuredConnection = Environment.GetEnvironmentVariable("EMARKET_TEST_SQLSERVER");
        Assert.False(string.IsNullOrWhiteSpace(configuredConnection),
            "EMARKET_TEST_SQLSERVER must point to a disposable SQL Server test instance.");

        var masterBuilder = new SqlConnectionStringBuilder(configuredConnection)
        {
            InitialCatalog = "master",
            ConnectTimeout = 30
        };
        var databaseName = $"ReplenishmentQuery_{Guid.NewGuid():N}";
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

            // This test focuses on SQL translation and execution for the planner's
            // scoped read queries. The synthetic branch deliberately has no related
            // business/order/product rows, so no product recommendations are emitted.
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE [dbo].[Branches] NOCHECK CONSTRAINT ALL;");

            var businessId = BusinessId.New();
            var branchResult = Branch.Create(
                businessId,
                "Integration Branch",
                "Test Address",
                "Batman",
                "Merkez",
                "+905000000000",
                null,
                null,
                isMain: true);
            Assert.True(branchResult.IsSuccess);
            var branch = branchResult.Value!;
            db.Branches.Add(branch);
            await db.SaveChangesAsync();

            var planner = new MerchantReplenishmentPlanningService(
                db,
                new AuthenticatedCurrentUser(),
                new AllowBusinessAuthorization());

            var plan = await planner.PlanAsync(
                businessId.Value,
                branch.Id.Value,
                serviceLevelPercent: 95,
                lookbackDays: 28);

            Assert.Equal(businessId.Value, plan.BusinessId);
            Assert.Equal(28, plan.LookbackDays);
            Assert.Equal(95, plan.ServiceLevelPercent);
            Assert.Empty(plan.Products);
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

        throw new InvalidOperationException("SQL Server did not become ready within 60 seconds.", lastError);
    }

    private sealed class AuthenticatedCurrentUser : ICurrentUser
    {
        public UserId? UserId { get; } = UserId.New();
        public BusinessId? BusinessId => null;
        public string? Email => "replenishment-integration@test.invalid";
        public bool IsAuthenticated => true;
        public IReadOnlyCollection<string> Roles => ["Seller"];
        public BusinessRole? BusinessRole => null;
        public bool IsInRole(string role) => Roles.Contains(role, StringComparer.Ordinal);
    }

    private sealed class AllowBusinessAuthorization : IBusinessAuthorization
    {
        public Task<bool> IsMemberAsync(
            BusinessId businessId,
            UserId userId,
            CancellationToken cancellationToken = default) => Task.FromResult(true);

        public Task<bool> HasRoleAsync(
            BusinessId businessId,
            UserId userId,
            BusinessRole role,
            CancellationToken cancellationToken = default) => Task.FromResult(true);

        public Task<bool> HasPermissionAsync(
            BusinessId businessId,
            string permission,
            CancellationToken cancellationToken = default) => Task.FromResult(true);

        public Task<bool> HasPermissionOnAnyBusinessAsync(
            string permission,
            CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
