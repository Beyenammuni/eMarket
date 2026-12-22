using eMarket.Application.AI.DecisionEngine;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Businesses.ValueObjects;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Identity;
using eMarket.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace eMarket.IntegrationTests;

public sealed class MerchantReplenishmentSqlServerQueryTests
{
    [Fact]
    public async Task Planner_executes_branch_sales_inventory_product_and_supplier_queries_on_sql_server()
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
            // scoped read queries. The synthetic branch has no matching product row, but a
            // stock row supplies a product ID so the product and supplier-offer
            // collection predicates are also translated and executed by SQL Server.
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE [dbo].[Branches] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[BranchInventories] NOCHECK CONSTRAINT ALL;");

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
            db.BranchInventories.Add(
                BranchInventory.Create(branch.Id, ProductId.New(), null, 8));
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

            var foreignBranchResult = Branch.Create(
                BusinessId.New(),
                "Foreign Integration Branch",
                "Other Test Address",
                "Batman",
                "Merkez",
                "+905000000001",
                null,
                null);
            Assert.True(foreignBranchResult.IsSuccess);
            db.Branches.Add(foreignBranchResult.Value!);
            await db.SaveChangesAsync();

            await Assert.ThrowsAsync<KeyNotFoundException>(() => planner.PlanAsync(
                businessId.Value,
                foreignBranchResult.Value!.Id.Value,
                serviceLevelPercent: 95,
                lookbackDays: 28));

            var deniedPlanner = new MerchantReplenishmentPlanningService(
                db,
                new AuthenticatedCurrentUser(),
                new DenyBusinessAuthorization());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => deniedPlanner.PlanAsync(
                businessId.Value,
                branch.Id.Value,
                serviceLevelPercent: 95,
                lookbackDays: 28));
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

    private sealed class DenyBusinessAuthorization : IBusinessAuthorization
    {
        public Task<bool> IsMemberAsync(
            BusinessId businessId,
            UserId userId,
            CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task<bool> HasRoleAsync(
            BusinessId businessId,
            UserId userId,
            BusinessRole role,
            CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task<bool> HasPermissionAsync(
            BusinessId businessId,
            string permission,
            CancellationToken cancellationToken = default) => Task.FromResult(false);

        public Task<bool> HasPermissionOnAnyBusinessAsync(
            string permission,
            CancellationToken cancellationToken = default) => Task.FromResult(false);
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
