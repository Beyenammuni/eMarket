using System;
using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261229170000_AddInventoryWriteOffLedger")]
public partial class AddInventoryWriteOffLedger : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "InventoryWriteOffs",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RequestId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                InventoryLotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                VariantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ActorUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Quantity = table.Column<int>(type: "int", nullable: false),
                Reason = table.Column<int>(type: "int", nullable: false),
                Note = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InventoryWriteOffs", x => x.Id);
                table.CheckConstraint("CK_InventoryWriteOffs_Quantity", "[Quantity] > 0");
                table.CheckConstraint("CK_InventoryWriteOffs_Reason", "[Reason] BETWEEN 1 AND 5");
            });

        migrationBuilder.CreateIndex(
            name: "IX_InventoryWriteOffs_BusinessId_RequestId",
            table: "InventoryWriteOffs",
            columns: new[] { "BusinessId", "RequestId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_InventoryWriteOffs_BusinessId_BranchId_CreatedAtUtc",
            table: "InventoryWriteOffs",
            columns: new[] { "BusinessId", "BranchId", "CreatedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_InventoryWriteOffs_InventoryLotId",
            table: "InventoryWriteOffs",
            column: "InventoryLotId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable(name: "InventoryWriteOffs");
}
