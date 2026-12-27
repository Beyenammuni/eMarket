using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227170000_AddVariantAwareSupplierProcurement")]
public sealed class AddVariantAwareSupplierProcurement : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<Guid>(
            name: "VariantId", table: "ProducerSupplyOffers",
            type: "uniqueidentifier", nullable: true);

        migrationBuilder.DropIndex(
            name: "IX_ProducerSupplyOffers_ProducerBusinessId_ProductId",
            table: "ProducerSupplyOffers");

        migrationBuilder.CreateIndex(
            name: "IX_ProducerSupplyOffers_ProducerBusinessId_ProductId",
            table: "ProducerSupplyOffers",
            columns: new[] { "ProducerBusinessId", "ProductId" },
            unique: true,
            filter: "[VariantId] IS NULL");

        migrationBuilder.CreateIndex(
            name: "IX_ProducerSupplyOffers_ProducerBusinessId_ProductId_VariantId",
            table: "ProducerSupplyOffers",
            columns: new[] { "ProducerBusinessId", "ProductId", "VariantId" },
            unique: true,
            filter: "[VariantId] IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_ProducerSupplyOffers_ProductId_VariantId",
            table: "ProducerSupplyOffers",
            columns: new[] { "ProductId", "VariantId" });

        migrationBuilder.AddForeignKey(
            name: "FK_ProducerSupplyOffers_ProductVariants_ProductId_VariantId",
            table: "ProducerSupplyOffers",
            columns: new[] { "ProductId", "VariantId" },
            principalTable: "ProductVariants",
            principalColumns: new[] { "ProductId", "Id" },
            onDelete: ReferentialAction.Restrict);

        migrationBuilder.AddColumn<Guid>(
            name: "VariantId", table: "SupplierPurchaseOrders",
            type: "uniqueidentifier", nullable: true);

        migrationBuilder.DropIndex(
            name: "IX_SupplierPurchaseOrders_ProductId",
            table: "SupplierPurchaseOrders");

        migrationBuilder.CreateIndex(
            name: "IX_SupplierPurchaseOrders_ProductId_VariantId",
            table: "SupplierPurchaseOrders",
            columns: new[] { "ProductId", "VariantId" });

        migrationBuilder.AddForeignKey(
            name: "FK_SupplierPurchaseOrders_ProductVariants_ProductId_VariantId",
            table: "SupplierPurchaseOrders",
            columns: new[] { "ProductId", "VariantId" },
            principalTable: "ProductVariants",
            principalColumns: new[] { "ProductId", "Id" },
            onDelete: ReferentialAction.Restrict);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropForeignKey(
            name: "FK_SupplierPurchaseOrders_ProductVariants_ProductId_VariantId",
            table: "SupplierPurchaseOrders");
        migrationBuilder.DropIndex(
            name: "IX_SupplierPurchaseOrders_ProductId_VariantId",
            table: "SupplierPurchaseOrders");
        migrationBuilder.CreateIndex(
            name: "IX_SupplierPurchaseOrders_ProductId",
            table: "SupplierPurchaseOrders",
            column: "ProductId");
        migrationBuilder.DropColumn(name: "VariantId", table: "SupplierPurchaseOrders");

        migrationBuilder.DropForeignKey(
            name: "FK_ProducerSupplyOffers_ProductVariants_ProductId_VariantId",
            table: "ProducerSupplyOffers");
        migrationBuilder.DropIndex(
            name: "IX_ProducerSupplyOffers_ProducerBusinessId_ProductId",
            table: "ProducerSupplyOffers");
        migrationBuilder.DropIndex(
            name: "IX_ProducerSupplyOffers_ProducerBusinessId_ProductId_VariantId",
            table: "ProducerSupplyOffers");
        migrationBuilder.DropIndex(
            name: "IX_ProducerSupplyOffers_ProductId_VariantId",
            table: "ProducerSupplyOffers");
        migrationBuilder.DropColumn(name: "VariantId", table: "ProducerSupplyOffers");

        migrationBuilder.CreateIndex(
            name: "IX_ProducerSupplyOffers_ProducerBusinessId_ProductId",
            table: "ProducerSupplyOffers",
            columns: new[] { "ProducerBusinessId", "ProductId" },
            unique: true);
    }
}
