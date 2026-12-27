using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227130000_AddCustomerWishlist")]
public sealed class AddCustomerWishlist : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "CustomerWishlistItems",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CustomerId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_CustomerWishlistItems", x => x.Id);
                table.ForeignKey(
                    name: "FK_CustomerWishlistItems_Users_CustomerId",
                    column: x => x.CustomerId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_CustomerWishlistItems_Products_ProductId",
                    column: x => x.ProductId,
                    principalTable: "Products",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "IX_CustomerWishlistItems_CustomerId_ProductId",
            table: "CustomerWishlistItems",
            columns: new[] { "CustomerId", "ProductId" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_CustomerWishlistItems_CustomerId_CreatedAtUtc",
            table: "CustomerWishlistItems",
            columns: new[] { "CustomerId", "CreatedAtUtc" });

        migrationBuilder.CreateIndex(
            name: "IX_CustomerWishlistItems_ProductId",
            table: "CustomerWishlistItems",
            column: "ProductId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "CustomerWishlistItems");
    }
}
