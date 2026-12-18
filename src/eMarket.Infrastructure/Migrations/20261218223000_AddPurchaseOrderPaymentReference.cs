using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261218223000_AddPurchaseOrderPaymentReference")]
public sealed class AddPurchaseOrderPaymentReference : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "PurchaseOrderId",
            table: "Payments",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_Payments_PurchaseOrderId",
            table: "Payments",
            column: "PurchaseOrderId");

        migrationBuilder.AddForeignKey(
            name: "FK_Payments_SupplierPurchaseOrders_PurchaseOrderId",
            table: "Payments",
            column: "PurchaseOrderId",
            principalTable: "SupplierPurchaseOrders",
            principalColumn: "Id",
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_Payments_SupplierPurchaseOrders_PurchaseOrderId",
            table: "Payments");

        migrationBuilder.DropIndex(
            name: "IX_Payments_PurchaseOrderId",
            table: "Payments");

        migrationBuilder.DropColumn(
            name: "PurchaseOrderId",
            table: "Payments");
    }
}
