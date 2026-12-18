using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261218181500_AddProducerSupplyOffers")]
public sealed class AddProducerSupplyOffers : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ProducerSupplyOffers",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProducerBusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ProductId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                AvailableUnits = table.Column<int>(type: "int", nullable: false),
                UnitPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                Currency = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                LeadTimeDays = table.Column<int>(type: "int", nullable: false),
                IsLocal = table.Column<bool>(type: "bit", nullable: false),
                IsVerified = table.Column<bool>(type: "bit", nullable: false),
                VerifiedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProducerSupplyOffers", x => x.Id);
                table.CheckConstraint("CK_ProducerSupplyOffers_Values",
                    "[AvailableUnits] >= 0 AND [UnitPrice] > 0 AND [LeadTimeDays] >= 0");
                table.ForeignKey("FK_ProducerSupplyOffers_Businesses_ProducerBusinessId",
                    x => x.ProducerBusinessId, "Businesses", "Id", onDelete: ReferentialAction.Restrict);
                table.ForeignKey("FK_ProducerSupplyOffers_Products_ProductId",
                    x => x.ProductId, "Products", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(name: "IX_ProducerSupplyOffers_ProducerBusinessId_ProductId",
            table: "ProducerSupplyOffers", columns: new[] { "ProducerBusinessId", "ProductId" }, unique: true);
        migrationBuilder.CreateIndex(name: "IX_ProducerSupplyOffers_ProductId_IsVerified_AvailableUnits",
            table: "ProducerSupplyOffers", columns: new[] { "ProductId", "IsVerified", "AvailableUnits" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable(name: "ProducerSupplyOffers");
}
