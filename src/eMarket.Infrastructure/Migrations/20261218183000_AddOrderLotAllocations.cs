using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261218183000_AddOrderLotAllocations")]
public sealed class AddOrderLotAllocations : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "OrderLotAllocations",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                LotId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Quantity = table.Column<int>(type: "int", nullable: false),
                AllocatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                RestoredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OrderLotAllocations", x => x.Id);
                table.CheckConstraint("CK_OrderLotAllocations_Quantity", "[Quantity] > 0");
                table.ForeignKey("FK_OrderLotAllocations_Orders_OrderId",
                    x => x.OrderId, "Orders", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_OrderLotAllocations_InventoryLots_LotId",
                    x => x.LotId, "InventoryLots", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_OrderLotAllocations_Branches_BranchId",
                    x => x.BranchId, "Branches", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_OrderLotAllocations_Products_ProductId",
                    x => x.ProductId, "Products", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(name: "IX_OrderLotAllocations_OrderId_LotId",
            table: "OrderLotAllocations", columns: new[] { "OrderId", "LotId" }, unique: true);
        migrationBuilder.CreateIndex(name: "IX_OrderLotAllocations_LotId",
            table: "OrderLotAllocations", column: "LotId");
        migrationBuilder.CreateIndex(name: "IX_OrderLotAllocations_BranchId",
            table: "OrderLotAllocations", column: "BranchId");
        migrationBuilder.CreateIndex(name: "IX_OrderLotAllocations_ProductId",
            table: "OrderLotAllocations", column: "ProductId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable(name: "OrderLotAllocations");
}
