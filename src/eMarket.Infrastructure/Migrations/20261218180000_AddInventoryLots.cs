using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261218180000_AddInventoryLots")]
public sealed class AddInventoryLots : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "InventoryLots",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                VariantId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                LotCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                ReceivedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                ExpiryDate = table.Column<DateOnly>(type: "date", nullable: true),
                QuantityReceived = table.Column<int>(type: "int", nullable: false),
                QuantityRemaining = table.Column<int>(type: "int", nullable: false),
                ReservedQuantity = table.Column<int>(type: "int", nullable: false),
                StorageCondition = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                StorageVerifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                IsBlocked = table.Column<bool>(type: "bit", nullable: false),
                BlockReason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_InventoryLots", x => x.Id);
                table.CheckConstraint("CK_InventoryLots_Quantities",
                    "[QuantityReceived] > 0 AND [QuantityRemaining] >= 0 AND [ReservedQuantity] >= 0 AND [ReservedQuantity] <= [QuantityRemaining] AND [QuantityRemaining] <= [QuantityReceived]");
                table.ForeignKey("FK_InventoryLots_Branches_BranchId", x => x.BranchId, "Branches", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_InventoryLots_Products_ProductId", x => x.ProductId, "Products", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_InventoryLots_ProductVariants_ProductId_VariantId",
                    x => new { x.ProductId, x.VariantId }, "ProductVariants", new[] { "ProductId", "Id" }, onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(name: "IX_InventoryLots_BranchId_LotCode", table: "InventoryLots",
            columns: new[] { "BranchId", "LotCode" }, unique: true);
        migrationBuilder.CreateIndex(name: "IX_InventoryLots_BranchId_ProductId_ExpiryDate", table: "InventoryLots",
            columns: new[] { "BranchId", "ProductId", "ExpiryDate" });
        migrationBuilder.CreateIndex(name: "IX_InventoryLots_ProductId", table: "InventoryLots", column: "ProductId");
        migrationBuilder.CreateIndex(name: "IX_InventoryLots_ProductId_VariantId", table: "InventoryLots",
            columns: new[] { "ProductId", "VariantId" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable(name: "InventoryLots");
}
