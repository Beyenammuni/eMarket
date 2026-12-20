using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261220210000_AddMarketplaceApprovalReconciliationAudit")]
public sealed class AddMarketplaceApprovalReconciliationAudit : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "ReconciledAtUtc",
            table: "MarketplaceItemApprovals",
            type: "datetime2",
            nullable: true);

        migrationBuilder.AddColumn<Guid>(
            name: "ReconciledByUserId",
            table: "MarketplaceItemApprovals",
            type: "uniqueidentifier",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ReconciliationReference",
            table: "MarketplaceItemApprovals",
            type: "nvarchar(200)",
            maxLength: 200,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ReconciliationNote",
            table: "MarketplaceItemApprovals",
            type: "nvarchar(1000)",
            maxLength: 1000,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "ReconciledAtUtc", table: "MarketplaceItemApprovals");
        migrationBuilder.DropColumn(name: "ReconciledByUserId", table: "MarketplaceItemApprovals");
        migrationBuilder.DropColumn(name: "ReconciliationReference", table: "MarketplaceItemApprovals");
        migrationBuilder.DropColumn(name: "ReconciliationNote", table: "MarketplaceItemApprovals");
    }
}
