using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261218190000_AddSupplierPurchaseOrders")]
public sealed class AddSupplierPurchaseOrders : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SupplierPurchaseOrders",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BuyerBusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                DestinationBranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SupplierBusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SupplyOfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CommissionPolicyId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OrderedUnits = table.Column<int>(type: "int", nullable: false),
                ReceivedUnits = table.Column<int>(type: "int", nullable: false),
                UnitPriceSnapshot = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                Currency = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                OrderedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                ReceivedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                CommissionRateSnapshot = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                PlatformCommissionAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                SupplierPayableAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                Status = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                AcceptedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                PaymentConfirmedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SupplierPurchaseOrders", x => x.Id);
                table.CheckConstraint("CK_SupplierPurchaseOrders_Units", "[OrderedUnits] > 0 AND [ReceivedUnits] >= 0 AND [ReceivedUnits] <= [OrderedUnits]");
                table.CheckConstraint("CK_SupplierPurchaseOrders_Amounts", "[UnitPriceSnapshot] > 0 AND [OrderedAmount] >= 0 AND [ReceivedAmount] >= 0 AND [PlatformCommissionAmount] >= 0 AND [SupplierPayableAmount] >= 0");
                table.CheckConstraint("CK_SupplierPurchaseOrders_CommissionRate", "[CommissionRateSnapshot] >= 0 AND [CommissionRateSnapshot] <= 100");
                table.ForeignKey("FK_SupplierPurchaseOrders_Businesses_BuyerBusinessId", x => x.BuyerBusinessId, "Businesses", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_SupplierPurchaseOrders_Branches_DestinationBranchId", x => x.DestinationBranchId, "Branches", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_SupplierPurchaseOrders_Businesses_SupplierBusinessId", x => x.SupplierBusinessId, "Businesses", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_SupplierPurchaseOrders_Products_ProductId", x => x.ProductId, "Products", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_SupplierPurchaseOrders_ProducerSupplyOffers_SupplyOfferId", x => x.SupplyOfferId, "ProducerSupplyOffers", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_SupplierPurchaseOrders_B2BCommissionPolicies_CommissionPolicyId", x => x.CommissionPolicyId, "B2BCommissionPolicies", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("IX_SupplierPurchaseOrders_BuyerBusinessId_CreatedAtUtc", "SupplierPurchaseOrders", new[] { "BuyerBusinessId", "CreatedAtUtc" });
        migrationBuilder.CreateIndex("IX_SupplierPurchaseOrders_SupplierBusinessId_Status_CreatedAtUtc", "SupplierPurchaseOrders", new[] { "SupplierBusinessId", "Status", "CreatedAtUtc" });
        migrationBuilder.CreateIndex("IX_SupplierPurchaseOrders_SupplyOfferId", "SupplierPurchaseOrders", "SupplyOfferId");
        migrationBuilder.CreateIndex("IX_SupplierPurchaseOrders_CommissionPolicyId", "SupplierPurchaseOrders", "CommissionPolicyId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable("SupplierPurchaseOrders");
}
