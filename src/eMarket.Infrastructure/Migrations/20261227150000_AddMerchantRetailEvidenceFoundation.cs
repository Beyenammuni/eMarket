using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227150000_AddMerchantRetailEvidenceFoundation")]
public sealed class AddMerchantRetailEvidenceFoundation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MerchantDailyCloseouts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                TimeZoneId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Source = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                IdempotencyKey = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                ClosedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ClosedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                ReconciliationStatus = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                ExternalReference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MerchantDailyCloseouts", x => x.Id);
                table.ForeignKey("FK_MerchantDailyCloseouts_Businesses_BusinessId", x => x.BusinessId, "Businesses", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_MerchantDailyCloseouts_Branches_BranchId", x => x.BranchId, "Branches", "Id", onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_MerchantDailyCloseouts_ReconciliationStatus", "[ReconciliationStatus] IN ('Reconciled','Pending','Exception')");
            });

        migrationBuilder.CreateTable(
            name: "MerchantInventoryAvailabilityObservations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                VariantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                CapturedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                OnHandUnits = table.Column<int>(type: "int", nullable: false),
                ReservedUnits = table.Column<int>(type: "int", nullable: false),
                UnavailableUnits = table.Column<int>(type: "int", nullable: false),
                SellableUnits = table.Column<int>(type: "int", nullable: false),
                Source = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                SourceRecordKey = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MerchantInventoryAvailabilityObservations", x => x.Id);
                table.ForeignKey("FK_MerchantInventoryAvailabilityObservations_Businesses_BusinessId", x => x.BusinessId, "Businesses", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_MerchantInventoryAvailabilityObservations_Branches_BranchId", x => x.BranchId, "Branches", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_MerchantInventoryAvailabilityObservations_Products_ProductId", x => x.ProductId, "Products", "Id", onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_MerchantInventoryAvailabilityObservations_Quantities", "[OnHandUnits] >= 0 AND [ReservedUnits] >= 0 AND [UnavailableUnits] >= 0 AND [SellableUnits] >= 0 AND [ReservedUnits] + [UnavailableUnits] <= [OnHandUnits] AND [SellableUnits] = [OnHandUnits] - [ReservedUnits] - [UnavailableUnits]");
            });

        migrationBuilder.CreateTable(
            name: "MerchantUnfulfilledDemandEvents",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                VariantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                OccurredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                RequestedUnits = table.Column<int>(type: "int", nullable: false),
                FulfilledUnits = table.Column<int>(type: "int", nullable: false),
                UnavailableUnits = table.Column<int>(type: "int", nullable: false),
                Reason = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                Source = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                SourceEventKey = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MerchantUnfulfilledDemandEvents", x => x.Id);
                table.ForeignKey("FK_MerchantUnfulfilledDemandEvents_Businesses_BusinessId", x => x.BusinessId, "Businesses", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_MerchantUnfulfilledDemandEvents_Branches_BranchId", x => x.BranchId, "Branches", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_MerchantUnfulfilledDemandEvents_Products_ProductId", x => x.ProductId, "Products", "Id", onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_MerchantUnfulfilledDemandEvents_Units", "[RequestedUnits] > 0 AND [FulfilledUnits] >= 0 AND [UnavailableUnits] >= 0 AND [FulfilledUnits] <= [RequestedUnits] AND [UnavailableUnits] = [RequestedUnits] - [FulfilledUnits]");
            });

        migrationBuilder.CreateTable(
            name: "MerchantDailySalesObservations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                VariantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                BusinessDate = table.Column<DateOnly>(type: "date", nullable: false),
                UnitsSold = table.Column<int>(type: "int", nullable: false),
                ReturnedUnits = table.Column<int>(type: "int", nullable: false),
                CancelledUnits = table.Column<int>(type: "int", nullable: false),
                GrossRevenue = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                NetRevenue = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                DiscountAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                IsComplete = table.Column<bool>(type: "bit", nullable: false),
                IsExplicitZeroSales = table.Column<bool>(type: "bit", nullable: false),
                Source = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                SourceRecordKey = table.Column<string>(type: "nvarchar(180)", maxLength: 180, nullable: false),
                ObservedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                CloseoutId = table.Column<Guid>(type: "uniqueidentifier", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MerchantDailySalesObservations", x => x.Id);
                table.ForeignKey("FK_MerchantDailySalesObservations_Businesses_BusinessId", x => x.BusinessId, "Businesses", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_MerchantDailySalesObservations_Branches_BranchId", x => x.BranchId, "Branches", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_MerchantDailySalesObservations_Products_ProductId", x => x.ProductId, "Products", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_MerchantDailySalesObservations_MerchantDailyCloseouts_CloseoutId", x => x.CloseoutId, "MerchantDailyCloseouts", "Id", onDelete: ReferentialAction.Restrict);
                table.CheckConstraint("CK_MerchantDailySalesObservations_Units", "[UnitsSold] >= 0 AND [ReturnedUnits] >= 0 AND [CancelledUnits] >= 0 AND [ReturnedUnits] <= [UnitsSold]");
                table.CheckConstraint("CK_MerchantDailySalesObservations_Revenue", "[GrossRevenue] >= 0 AND [NetRevenue] >= 0 AND [DiscountAmount] >= 0 AND [NetRevenue] <= [GrossRevenue]");
                table.CheckConstraint("CK_MerchantDailySalesObservations_ExplicitZero", "([IsComplete] = 0 OR [CloseoutId] IS NOT NULL) AND ([IsExplicitZeroSales] = 0 OR ([IsComplete] = 1 AND [UnitsSold] = 0 AND [ReturnedUnits] = 0 AND [CancelledUnits] = 0 AND [GrossRevenue] = 0 AND [NetRevenue] = 0 AND [DiscountAmount] = 0 AND [CloseoutId] IS NOT NULL))");
            });

        migrationBuilder.CreateIndex("IX_MerchantDailyCloseouts_BusinessId", "MerchantDailyCloseouts", "BusinessId");
        migrationBuilder.CreateIndex("IX_MerchantDailyCloseouts_BranchId", "MerchantDailyCloseouts", "BranchId");
        migrationBuilder.CreateIndex("IX_MerchantDailyCloseouts_BusinessId_BranchId_BusinessDate", "MerchantDailyCloseouts", new[] { "BusinessId", "BranchId", "BusinessDate" }, unique: true);
        migrationBuilder.CreateIndex("IX_MerchantDailyCloseouts_BusinessId_IdempotencyKey", "MerchantDailyCloseouts", new[] { "BusinessId", "IdempotencyKey" }, unique: true);
        migrationBuilder.CreateIndex("IX_MerchantDailyCloseouts_BusinessId_BranchId_ClosedAtUtc", "MerchantDailyCloseouts", new[] { "BusinessId", "BranchId", "ClosedAtUtc" });

        migrationBuilder.CreateIndex("IX_MerchantInventoryAvailabilityObservations_BusinessId", "MerchantInventoryAvailabilityObservations", "BusinessId");
        migrationBuilder.CreateIndex("IX_MerchantInventoryAvailabilityObservations_BranchId", "MerchantInventoryAvailabilityObservations", "BranchId");
        migrationBuilder.CreateIndex("IX_MerchantInventoryAvailabilityObservations_ProductId", "MerchantInventoryAvailabilityObservations", "ProductId");
        migrationBuilder.CreateIndex("IX_MerchantInventoryAvailabilityObservations_BusinessId_SourceRecordKey", "MerchantInventoryAvailabilityObservations", new[] { "BusinessId", "SourceRecordKey" }, unique: true);
        migrationBuilder.CreateIndex("IX_MerchantInventoryAvailabilityObservations_BusinessId_BranchId_ProductId_VariantId_CapturedAtUtc", "MerchantInventoryAvailabilityObservations", new[] { "BusinessId", "BranchId", "ProductId", "VariantId", "CapturedAtUtc" });

        migrationBuilder.CreateIndex("IX_MerchantUnfulfilledDemandEvents_BusinessId", "MerchantUnfulfilledDemandEvents", "BusinessId");
        migrationBuilder.CreateIndex("IX_MerchantUnfulfilledDemandEvents_BranchId", "MerchantUnfulfilledDemandEvents", "BranchId");
        migrationBuilder.CreateIndex("IX_MerchantUnfulfilledDemandEvents_ProductId", "MerchantUnfulfilledDemandEvents", "ProductId");
        migrationBuilder.CreateIndex("IX_MerchantUnfulfilledDemandEvents_BusinessId_SourceEventKey", "MerchantUnfulfilledDemandEvents", new[] { "BusinessId", "SourceEventKey" }, unique: true);
        migrationBuilder.CreateIndex("IX_MerchantUnfulfilledDemandEvents_BusinessId_BranchId_ProductId_VariantId_OccurredAtUtc", "MerchantUnfulfilledDemandEvents", new[] { "BusinessId", "BranchId", "ProductId", "VariantId", "OccurredAtUtc" });

        migrationBuilder.CreateIndex("IX_MerchantDailySalesObservations_BusinessId", "MerchantDailySalesObservations", "BusinessId");
        migrationBuilder.CreateIndex("IX_MerchantDailySalesObservations_BranchId", "MerchantDailySalesObservations", "BranchId");
        migrationBuilder.CreateIndex("IX_MerchantDailySalesObservations_ProductId", "MerchantDailySalesObservations", "ProductId");
        migrationBuilder.CreateIndex("IX_MerchantDailySalesObservations_CloseoutId", "MerchantDailySalesObservations", "CloseoutId");
        migrationBuilder.CreateIndex("IX_MerchantDailySalesObservations_BusinessId_SourceRecordKey", "MerchantDailySalesObservations", new[] { "BusinessId", "SourceRecordKey" }, unique: true);
        migrationBuilder.CreateIndex("IX_MerchantDailySalesObservations_BusinessId_BranchId_ProductId_BusinessDate", "MerchantDailySalesObservations", new[] { "BusinessId", "BranchId", "ProductId", "BusinessDate" }, unique: true, filter: "[VariantId] IS NULL");
        migrationBuilder.CreateIndex("IX_MerchantDailySalesObservations_BusinessId_BranchId_ProductId_VariantId_BusinessDate", "MerchantDailySalesObservations", new[] { "BusinessId", "BranchId", "ProductId", "VariantId", "BusinessDate" }, unique: true, filter: "[VariantId] IS NOT NULL");
        migrationBuilder.CreateIndex("IX_MerchantDailySalesObservations_BusinessId_BranchId_BusinessDate_IsComplete", "MerchantDailySalesObservations", new[] { "BusinessId", "BranchId", "BusinessDate", "IsComplete" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "MerchantDailySalesObservations");
        migrationBuilder.DropTable(name: "MerchantInventoryAvailabilityObservations");
        migrationBuilder.DropTable(name: "MerchantUnfulfilledDemandEvents");
        migrationBuilder.DropTable(name: "MerchantDailyCloseouts");
    }
}
