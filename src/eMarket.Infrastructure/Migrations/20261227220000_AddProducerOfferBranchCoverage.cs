using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227220000_AddProducerOfferBranchCoverage")]
public sealed class AddProducerOfferBranchCoverage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "ProducerSupplyOfferBranchCoverages",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SupplyOfferId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BranchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_ProducerSupplyOfferBranchCoverages", x => x.Id);
                table.ForeignKey(
                    name: "FK_ProducerSupplyOfferBranchCoverages_ProducerSupplyOffers_SupplyOfferId",
                    column: x => x.SupplyOfferId,
                    principalTable: "ProducerSupplyOffers",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_ProducerSupplyOfferBranchCoverages_Branches_BranchId",
                    column: x => x.BranchId,
                    principalTable: "Branches",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_ProducerSupplyOfferBranchCoverages_SupplyOfferId_BranchId",
            table: "ProducerSupplyOfferBranchCoverages",
            columns: new[] { "SupplyOfferId", "BranchId" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_ProducerSupplyOfferBranchCoverages_BranchId_IsActive",
            table: "ProducerSupplyOfferBranchCoverages",
            columns: new[] { "BranchId", "IsActive" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "ProducerSupplyOfferBranchCoverages");
    }
}
