using eMarket.Application.AI.DecisionEngine;
using eMarket.Application.Common.Interfaces;
using eMarket.Domain.Businesses;
using eMarket.Domain.Common;
using eMarket.Domain.Catalog.Products.ValueObjects;
using eMarket.Domain.Catalog.Categories.ValueObjects;
using eMarket.Domain.Catalog.Categories;
using eMarket.Domain.Businesses.Entities;
using eMarket.Domain.Businesses.ValueObjects;
using eMarket.Domain.Catalog.Products;
using eMarket.Domain.Catalog.Products.Variants;
using eMarket.Domain.Inventory.Entities;
using eMarket.Domain.Identity;
using eMarket.Domain.Sales.Orders.ValueObjects;
using eMarket.Domain.Sales.Orders;
using eMarket.Domain.Procurement;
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

            // Populate the same disposable SQL Server database with real domain
            // entities so the test verifies the complete recommendation calculation,
            // not only whether EF can translate empty collection queries.
            await db.Database.ExecuteSqlRawAsync(
                "ALTER TABLE [dbo].[Categories] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[Products] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[Orders] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[OrderItems] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[InventoryLots] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[ProducerSupplyOffers] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[SupplierPurchaseOrders] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[Businesses] NOCHECK CONSTRAINT ALL; " +
                "ALTER TABLE [dbo].[BusinessMembers] NOCHECK CONSTRAINT ALL;");

            var categoryResult = Category.Create(
                businessId.Value, CategoryName.Create("Integration Test Category"));
            Assert.True(categoryResult.IsSuccess);
            var category = categoryResult.Value!;
            var productResult = Product.Create(
                BusinessId.Create(businessId.Value),
                category.Id,
                ProductName.Create("Replenishment Integration Product"),
                ProductDescription.Create("SQL Server calculation fixture"),
                Money.Create(10m, Currency.TRY),
                Sku.Create($"RPL-{Guid.NewGuid():N}"[..12]));
            Assert.True(productResult.IsSuccess);
            var product = productResult.Value!;
            Assert.True(product.Activate().IsSuccess);
            var variant = ProductVariant.Create(product.Id, "Large Pack", "RPL-LARGE", 12m, 0);
            Assert.True(product.AddVariant(variant).IsSuccess);

            var supplierMerchantDetails = BusinessMerchantDetails.Create(
                MerchantType.Personal,
                "Integration Supplier",
                "12345678901",
                null,
                null,
                "supplier@test.invalid",
                "+905000000002",
                "Supplier Test Address",
                "Batman",
                "Türkiye",
                "TR000000000000000000000000");
            Assert.True(supplierMerchantDetails.IsSuccess);

            var supplierBusinessResult = Business.Create(
                BusinessName.Create("Integration Supplier"),
                BusinessType.Grocery,
                supplierMerchantDetails.Value!,
                UserId.New());
            Assert.True(supplierBusinessResult.IsSuccess);
            var supplierBusiness = supplierBusinessResult.Value!;
            Assert.True(supplierBusiness.Approve().IsSuccess);
            Assert.True(supplierBusiness.SetIyzicoSubMerchant(
                "integration-submerchant-key", "SUCCESS").IsSuccess);
            Assert.True(supplierBusiness.Activate().IsSuccess);
            db.Businesses.Add(supplierBusiness);
            var supplierBusinessId = supplierBusiness.Id;
            var offerTimeUtc = DateTime.UtcNow;
            var offer = ProducerSupplyOffer.Create(
                supplierBusinessId, product.Id,
                availableUnits: 9, unitPrice: 8m, currency: "TRY",
                leadTimeDays: 5, nowUtc: offerTimeUtc,
                minimumOrderQuantity: 12, orderMultipleUnits: 5);
            offer.Verify(isLocal: true, verifiedAtUtc: offerTimeUtc.AddSeconds(1));
            var offerCoverage = ProducerSupplyOfferBranchCoverage.Create(
                offer.Id, branch.Id, offerTimeUtc);
            var variantOffer = ProducerSupplyOffer.Create(
                supplierBusinessId, product.Id,
                availableUnits: 100, unitPrice: 9m, currency: "TRY",
                leadTimeDays: 2, nowUtc: offerTimeUtc,
                variantId: variant.Id);
            variantOffer.Verify(isLocal: true, verifiedAtUtc: offerTimeUtc.AddSeconds(1));

            var eligibleLot = InventoryLot.Receive(
                branch.Id, product.Id, null, $"ELIGIBLE-{Guid.NewGuid():N}",
                offerTimeUtc, DateOnly.FromDateTime(offerTimeUtc).AddDays(30),
                quantity: 8, storageCondition: "Refrigerated");
            eligibleLot.VerifyStorage("Verified integration fixture", offerTimeUtc.AddSeconds(2));
            var blockedLot = InventoryLot.Receive(
                branch.Id, product.Id, null, $"BLOCKED-{Guid.NewGuid():N}",
                offerTimeUtc, DateOnly.FromDateTime(offerTimeUtc).AddDays(30),
                quantity: 7, storageCondition: "Refrigerated");
            blockedLot.Block("Quality hold", offerTimeUtc.AddSeconds(2));
            var variantLot = InventoryLot.Receive(
                branch.Id, product.Id, variant.Id, $"VARIANT-{Guid.NewGuid():N}",
                offerTimeUtc, DateOnly.FromDateTime(offerTimeUtc).AddDays(30),
                quantity: 100, storageCondition: "Dry");
            variantLot.VerifyStorage("Verified variant fixture", offerTimeUtc.AddSeconds(2));

            var supplierOrderAccepted = SupplierPurchaseOrder.Submit(
                BusinessId.Create(businessId.Value), branch.Id, supplierBusinessId,
                offer.Id, Guid.NewGuid(), product.Id, orderedUnits: 5,
                unitPrice: 8m, currency: "TRY", commissionRate: 0m, nowUtc: offerTimeUtc, leadTimeDays: 5);
            supplierOrderAccepted.Accept(offerTimeUtc.AddSeconds(3));

            var supplierOrderPartial = SupplierPurchaseOrder.Submit(
                BusinessId.Create(businessId.Value), branch.Id, supplierBusinessId,
                offer.Id, Guid.NewGuid(), product.Id, orderedUnits: 5,
                unitPrice: 8m, currency: "TRY", commissionRate: 0m,
                nowUtc: offerTimeUtc, leadTimeDays: 5);
            supplierOrderPartial.Accept(offerTimeUtc.AddSeconds(3));
            supplierOrderPartial.RecordReceipt(2, offerTimeUtc.AddSeconds(4));
            var variantSupplierOrder = SupplierPurchaseOrder.Submit(
                BusinessId.Create(businessId.Value), branch.Id, supplierBusinessId,
                variantOffer.Id, Guid.NewGuid(), product.Id, orderedUnits: 7,
                unitPrice: 9m, currency: "TRY", commissionRate: 0m,
                nowUtc: offerTimeUtc, variantId: variant.Id, leadTimeDays: 2);
            variantSupplierOrder.Accept(offerTimeUtc.AddSeconds(3));

            var unacceptedSupplierOrder = SupplierPurchaseOrder.Submit(
                BusinessId.Create(businessId.Value), branch.Id, supplierBusinessId,
                offer.Id, Guid.NewGuid(), product.Id, orderedUnits: 4,
                unitPrice: 8m, currency: "TRY", commissionRate: 0m,
                nowUtc: offerTimeUtc, leadTimeDays: 5);
            var overdueSupplierOrder = SupplierPurchaseOrder.Submit(
                BusinessId.Create(businessId.Value), branch.Id, supplierBusinessId,
                offer.Id, Guid.NewGuid(), product.Id, orderedUnits: 2,
                unitPrice: 8m, currency: "TRY", commissionRate: 0m,
                nowUtc: offerTimeUtc, leadTimeDays: 0);
            overdueSupplierOrder.Accept(offerTimeUtc.AddSeconds(3));

            var deliveryAddress = DeliveryAddress.Create(
                "Integration Test Customer", "+905000000000",
                "Test address", "Batman", "Merkez", "72000",
                "Test", "Test Street", "1", "1", null, null);
            Assert.True(deliveryAddress.IsSuccess);

            var salesStartDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-14);
            var salesOrders = new List<(Order Order, DateTime CreatedAtUtc)>();
            for (var day = 0; day < 14; day++)
            {
                var orderResult = Order.Create(
                    UserId.New(), BusinessId.Create(businessId.Value),
                    branch.Id, deliveryAddress.Value!, 0m);
                Assert.True(orderResult.IsSuccess);
                var salesOrder = orderResult.Value!;
                Assert.True(salesOrder.AddItem(
                    product.Id, "Replenishment Integration Product",
                    Money.Create(10m, Currency.TRY),
                    Money.Zero(Currency.TRY),
                    Money.Create(10m, Currency.TRY),
                    quantity: 4).IsSuccess);
                Assert.True(salesOrder.MarkAsPaid().IsSuccess);
                var createdAt = salesStartDate.AddDays(day)
                    .ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
                salesOrders.Add((salesOrder, createdAt));
            }

            db.Categories.Add(category);
            db.Products.Add(product);
            db.ProducerSupplyOffers.AddRange(offer, variantOffer);
            db.ProducerSupplyOfferBranchCoverages.Add(offerCoverage);
            db.InventoryLots.AddRange(eligibleLot, blockedLot, variantLot);
            db.BranchInventories.AddRange(
                BranchInventory.Create(branch.Id, product.Id, null, 15),
                BranchInventory.Create(branch.Id, product.Id, variant.Id, 100));
            db.SupplierPurchaseOrders.AddRange(supplierOrderAccepted, supplierOrderPartial, variantSupplierOrder,
                unacceptedSupplierOrder, overdueSupplierOrder);
            db.Orders.AddRange(salesOrders.Select(x => x.Order));
            await db.SaveChangesAsync();

            foreach (var salesOrder in salesOrders)
            {
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"UPDATE [dbo].[Orders] SET [CreatedAt] = {salesOrder.CreatedAtUtc} WHERE [Id] = {salesOrder.Order.Id.Value}");
            }

            await using (var duplicateCoverageDb = new AppDbContext(options))
            {
                duplicateCoverageDb.ProducerSupplyOfferBranchCoverages.Add(
                    ProducerSupplyOfferBranchCoverage.Create(offer.Id, branch.Id, DateTime.UtcNow));
                await Assert.ThrowsAsync<DbUpdateException>(() =>
                    duplicateCoverageDb.SaveChangesAsync());
            }

            db.ChangeTracker.Clear();
            var populatedPlan = await planner.PlanAsync(
                businessId.Value,
                branch.Id.Value,
                serviceLevelPercent: 95,
                lookbackDays: 14);

            var recommendation = Assert.Single(populatedPlan.Products);
            Assert.Equal(product.Id.Value, recommendation.ProductId);
            Assert.Equal(14, recommendation.ObservedDays);
            Assert.Equal(14, recommendation.DaysWithSales);
            Assert.Equal(8, recommendation.EligibleOnHandUnits);
            Assert.Equal(8, recommendation.AcceptedInboundUnits);
            Assert.Contains(recommendation.Warnings,
                warning => warning.Contains("Overdue supplier inbound units (2) are excluded", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(recommendation.Warnings,
                warning => warning.Contains("Only accepted and partially received supplier orders", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(recommendation.Warnings,
                warning => warning.Contains("blocked, unverified, or expired", StringComparison.OrdinalIgnoreCase));

            var supplierScenario = Assert.Single(recommendation.SupplierScenarios);
            Assert.Equal(supplierBusinessId.Value, supplierScenario.SupplierBusinessId);
            Assert.True(supplierScenario.IsLocal);
            Assert.Equal("TRY", supplierScenario.Currency);
            Assert.Equal(8m, supplierScenario.UnitPrice);

            var calculation = supplierScenario.Calculation;
            Assert.Equal(5, calculation.LeadTimeDays);
            Assert.Equal(4m, calculation.AverageDailyDemand);
            Assert.Equal(0m, calculation.DailyDemandStandardDeviation);
            Assert.Equal(20m, calculation.LeadTimeDemand);
            Assert.Equal(0, calculation.SafetyStockUnits);
            Assert.Equal(20, calculation.ReorderPointUnits);
            Assert.Equal(16, calculation.InventoryPositionUnits);
            Assert.Equal(12, calculation.MinimumOrderQuantity);
            Assert.Equal(5, calculation.OrderMultipleUnits);
            Assert.Equal(15, calculation.SuggestedOrderUnits);
            Assert.Equal(9, calculation.SupplierAvailableUnits);
            Assert.Equal(6, calculation.SupplierCapacityShortfallUnits);
            Assert.False(calculation.SupplierCanFulfilSuggestion);

            // A zero-sales window must not turn an unobserved baseline into a
            // supplier recommendation, even when a verified offer exists.
            db.ChangeTracker.Clear();
            var salesOrderIds = salesOrders.Select(x => x.Order.Id).ToArray();
            var ordersToCancel = await db.Orders
                .Where(x => salesOrderIds.Contains(x.Id))
                .ToListAsync();
            foreach (var salesOrder in ordersToCancel)
                Assert.True(salesOrder.Cancel().IsSuccess);
            await db.SaveChangesAsync();

            var noSalesPlan = await planner.PlanAsync(
                businessId.Value,
                branch.Id.Value,
                serviceLevelPercent: 95,
                lookbackDays: 14);
            var noSalesRecommendation = Assert.Single(noSalesPlan.Products);
            Assert.Equal(0, noSalesRecommendation.DaysWithSales);
            Assert.Empty(noSalesRecommendation.SupplierScenarios);
            Assert.Contains(noSalesRecommendation.Warnings,
                warning => warning.Contains("supplier recommendations were withheld", StringComparison.OrdinalIgnoreCase));

            var sparseOrderResult = Order.Create(
                UserId.New(), BusinessId.Create(businessId.Value),
                branch.Id, deliveryAddress.Value!, 0m);
            Assert.True(sparseOrderResult.IsSuccess);
            var sparseOrder = sparseOrderResult.Value!;
            Assert.True(sparseOrder.AddItem(
                product.Id, "Replenishment Integration Product",
                Money.Create(10m, Currency.TRY),
                Money.Zero(Currency.TRY),
                Money.Create(10m, Currency.TRY),
                quantity: 2).IsSuccess);
            Assert.True(sparseOrder.MarkAsPaid().IsSuccess);
            db.Orders.Add(sparseOrder);
            await db.SaveChangesAsync();

            var sparseSalesDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-3)
                .ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE [dbo].[Orders] SET [CreatedAt] = {sparseSalesDate} WHERE [Id] = {sparseOrder.Id.Value}");

            db.ChangeTracker.Clear();
            var sparsePlan = await planner.PlanAsync(
                businessId.Value,
                branch.Id.Value,
                serviceLevelPercent: 95,
                lookbackDays: 14);
            var sparseRecommendation = Assert.Single(sparsePlan.Products);
            Assert.Equal(1, sparseRecommendation.DaysWithSales);
            Assert.Contains(sparseRecommendation.Warnings,
                warning => warning.Contains("at least 6 selling days", StringComparison.OrdinalIgnoreCase));
            Assert.Contains(sparseRecommendation.Warnings,
                warning => warning.Contains("low-coverage estimates", StringComparison.OrdinalIgnoreCase));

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
