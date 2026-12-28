using eMarket.Application.Common.IRepositories;
using eMarket.Domain.Businesses;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Catalog.Categories.ValueObjects;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Catalog.Products.Variants;
using eMarket.Domain.Common;
using eMarket.Domain.Inventory.Entities;
using eMarket.Infrastructure.Persistence;
using eMarket.Infrastructure.Persistence.Repositories;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace eMarket.IntegrationTests;

public sealed class ProductInventoryAvailabilitySqlServerTests
{
    [Fact]
    public async Task Product_repository_uses_active_branch_inventory_and_reservations_for_stock_reads()
    {
        var configuredConnection = Environment.GetEnvironmentVariable("EMARKET_TEST_SQLSERVER");
        Assert.False(string.IsNullOrWhiteSpace(configuredConnection),
            "EMARKET_TEST_SQLSERVER must point to a disposable SQL Server test instance.");

        var masterBuilder = new SqlConnectionStringBuilder(configuredConnection)
        {
            InitialCatalog = "master",
            ConnectTimeout = 30
        };
        var databaseName = $"ProductInventory_{Guid.NewGuid():N}";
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

            // The disposable database uses synthetic business identifiers. Disable
            // only relational FKs for fixture setup; queries and indexes remain SQL Server-backed.
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE [dbo].[Branches] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[Categories] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[Products] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[ProductVariants] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[BranchInventories] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[InventoryLots] NOCHECK CONSTRAINT ALL;");

            var businessId = BusinessId.New();
            var branchOne = CreateBranch(businessId, "Branch One", isMain: true);
            var branchTwo = CreateBranch(businessId, "Branch Two");
            var inactiveBranch = CreateBranch(businessId, "Inactive Branch");
            inactiveBranch.Deactivate();

            var categoryResult = Category.Create(
                businessId,
                CategoryName.Create("Inventory Integration Category"));
            Assert.True(categoryResult.IsSuccess);
            var category = categoryResult.Value!;

            var productOneResult = Product.Create(
                businessId,
                category.Id,
                ProductName.Create("Branch Stock Product"),
                ProductDescription.Create("SQL Server inventory fixture"),
                Money.Create(10m, Currency.TRY),
                Sku.Create($"INV-{Guid.NewGuid():N}"[..12]));
            Assert.True(productOneResult.IsSuccess);
            var productOne = productOneResult.Value!;
            Assert.True(productOne.Activate().IsSuccess);

            var productTwoResult = Product.Create(
                businessId,
                category.Id,
                ProductName.Create("Other Branch Product"),
                ProductDescription.Create("SQL Server inventory fixture"),
                Money.Create(12m, Currency.TRY),
                Sku.Create($"INV-{Guid.NewGuid():N}"[..12]));
            Assert.True(productTwoResult.IsSuccess);
            var productTwo = productTwoResult.Value!;
            Assert.True(productTwo.Activate().IsSuccess);

            var productThreeResult = Product.Create(
                businessId,
                category.Id,
                ProductName.Create("Unverified Lot Product"),
                ProductDescription.Create("SQL Server inventory fixture"),
                Money.Create(14m, Currency.TRY),
                Sku.Create($"INV-{Guid.NewGuid():N}"[..12]));
            Assert.True(productThreeResult.IsSuccess);
            var productThree = productThreeResult.Value!;
            Assert.True(productThree.Activate().IsSuccess);

            var variant = ProductVariant.Create(
                productOne.Id, "Blue", "INV-BLUE", 11m, stockQuantity: 0);
            Assert.True(productOne.AddVariant(variant).IsSuccess);

            db.Branches.AddRange(branchOne, branchTwo, inactiveBranch);
            db.Categories.Add(category);
            db.Products.AddRange(productOne, productTwo, productThree);

            var parentOneBranchOne = BranchInventory.Create(
                branchOne.Id, productOne.Id, null, quantity: 8);
            parentOneBranchOne.ReserveStock(2);
            var parentOneBranchTwo = BranchInventory.Create(
                branchTwo.Id, productOne.Id, null, quantity: 5);
            parentOneBranchTwo.ReserveStock(1);
            var parentOneInactive = BranchInventory.Create(
                inactiveBranch.Id, productOne.Id, null, quantity: 100);
            var variantBranchOne = BranchInventory.Create(
                branchOne.Id, productOne.Id, variant.Id, quantity: 7);
            variantBranchOne.ReserveStock(3);
            var productTwoBranchTwo = BranchInventory.Create(
                branchTwo.Id, productTwo.Id, null, quantity: 4);
            var productThreeBranchOne = BranchInventory.Create(
                branchOne.Id, productThree.Id, null, quantity: 5);

            var now = DateTime.UtcNow;
            var today = DateOnly.FromDateTime(now);
            var eligibleParentLot = InventoryLot.Receive(
                branchOne.Id, productOne.Id, null,
                "LOT-PARENT-ELIGIBLE", now, today.AddDays(10), 3, "Ambient");
            eligibleParentLot.VerifyStorage("Verified", now.AddMinutes(1));
            var unverifiedParentLot = InventoryLot.Receive(
                branchOne.Id, productOne.Id, null,
                "LOT-PARENT-UNVERIFIED", now, today.AddDays(10), 2, "Ambient");
            var eligibleVariantLot = InventoryLot.Receive(
                branchOne.Id, productOne.Id, variant.Id,
                "LOT-VARIANT-ELIGIBLE", now, today.AddDays(10), 2, "Ambient");
            eligibleVariantLot.VerifyStorage("Verified", now.AddMinutes(1));
            var unverifiedVariantLot = InventoryLot.Receive(
                branchOne.Id, productOne.Id, variant.Id,
                "LOT-VARIANT-UNVERIFIED", now, today.AddDays(10), 1, "Ambient");
            var unverifiedOnlyLot = InventoryLot.Receive(
                branchOne.Id, productThree.Id, null,
                "LOT-ONLY-UNVERIFIED", now, today.AddDays(10), 5, "Ambient");

            db.BranchInventories.AddRange(
                parentOneBranchOne,
                parentOneBranchTwo,
                parentOneInactive,
                variantBranchOne,
                productTwoBranchTwo,
                productThreeBranchOne);
            db.InventoryLots.AddRange(
                eligibleParentLot,
                unverifiedParentLot,
                eligibleVariantLot,
                unverifiedVariantLot,
                unverifiedOnlyLot);
            await db.SaveChangesAsync();

            var repository = new ProductRepository(db);
            var allBranchStock = await repository.GetStockAvailabilityAsync(
                [productOne.Id, productTwo.Id, productThree.Id]);
            var selectedBranchStock = await repository.GetStockAvailabilityAsync(
                [productOne.Id, productTwo.Id],
                branchOne.Id.Value);

            Assert.Equal(8, allBranchStock.Single(
                item => item.ProductId == productOne.Id.Value && item.VariantId is null).AvailableQuantity);
            Assert.Equal(3, allBranchStock.Single(
                item => item.ProductId == productOne.Id.Value && item.VariantId == variant.Id).AvailableQuantity);
            Assert.Equal(4, allBranchStock.Single(
                item => item.ProductId == productTwo.Id.Value && item.VariantId is null).AvailableQuantity);
            Assert.Equal(0, allBranchStock.Single(
                item => item.ProductId == productThree.Id.Value && item.VariantId is null).AvailableQuantity);

            Assert.Equal(4, selectedBranchStock.Single(
                item => item.ProductId == productOne.Id.Value && item.VariantId is null).AvailableQuantity);
            Assert.Equal(3, selectedBranchStock.Single(
                item => item.ProductId == productOne.Id.Value && item.VariantId == variant.Id).AvailableQuantity);
            Assert.DoesNotContain(
                selectedBranchStock,
                item => item.ProductId == productTwo.Id.Value);

            var (branchProducts, totalCount) = await repository.GetPagedAsync(
                page: 1,
                pageSize: 100,
                search: null,
                businessId: businessId,
                categoryId: null,
                sortBy: null,
                sortDescending: false,
                cancellationToken: CancellationToken.None,
                activeOnly: true,
                inStockOnly: true,
                branchId: branchOne.Id.Value);

            Assert.Equal(1, totalCount);
            Assert.Single(branchProducts);
            Assert.Equal(productOne.Id, branchProducts[0].Id);
        }
        finally
        {
            await using var master = new SqlConnection(masterBuilder.ConnectionString);
            await OpenWithRetryAsync(master);
            await using var drop = master.CreateCommand();
            drop.CommandText = $"""
                IF DB_ID(N'{databaseName}') IS NOT NULL
                BEGIN
                    ALTER DATABASE {quotedDatabaseName} SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                    DROP DATABASE {quotedDatabaseName};
                END;
                """;
            await drop.ExecuteNonQueryAsync();
        }
    }

    private static Branch CreateBranch(BusinessId businessId, string name, bool isMain = false)
    {
        var result = Branch.Create(
            businessId,
            name,
            "Integration Test Address",
            "Batman",
            "Merkez",
            "+905000000000",
            null,
            null,
            isMain);
        Assert.True(result.IsSuccess);
        return result.Value!;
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
            catch (SqlException) when (attempt < 8)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
    }
}
