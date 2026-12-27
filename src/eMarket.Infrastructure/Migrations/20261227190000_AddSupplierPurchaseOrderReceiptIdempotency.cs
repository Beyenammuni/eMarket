using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227190000_AddSupplierPurchaseOrderReceiptIdempotency")]
public sealed class AddSupplierPurchaseOrderReceiptIdempotency : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SupplierPurchaseOrderReceipts",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SupplierPurchaseOrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                InventoryLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                IdempotencyKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                Quantity = table.Column<int>(type: "int", nullable: false),
                LotCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                StorageCondition = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                ReceivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SupplierPurchaseOrderReceipts", x => x.Id);
                table.CheckConstraint("CK_SupplierPurchaseOrderReceipts_Quantity", "[Quantity] > 0");
                table.ForeignKey(
                    name: "FK_SupplierPurchaseOrderReceipts_SupplierPurchaseOrders_SupplierPurchaseOrderId",
                    column: x => x.SupplierPurchaseOrderId,
                    principalTable: "SupplierPurchaseOrders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_SupplierPurchaseOrderReceipts_InventoryLots_InventoryLotId",
                    column: x => x.InventoryLotId,
                    principalTable: "InventoryLots",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SupplierPurchaseOrderReceipts_SupplierPurchaseOrderId_IdempotencyKey",
            table: "SupplierPurchaseOrderReceipts",
            columns: new[] { "SupplierPurchaseOrderId", "IdempotencyKey" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_SupplierPurchaseOrderReceipts_InventoryLotId",
            table: "SupplierPurchaseOrderReceipts",
            column: "InventoryLotId",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_SupplierPurchaseOrderReceipts_SupplierPurchaseOrderId_ReceivedAtUtc",
            table: "SupplierPurchaseOrderReceipts",
            columns: new[] { "SupplierPurchaseOrderId", "ReceivedAtUtc" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "SupplierPurchaseOrderReceipts");
    }
}
