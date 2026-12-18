using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261218213000_AddPlatformRevenueLedger")]
public sealed class AddPlatformRevenueLedger : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PlatformRevenueLedgerEntries",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Category = table.Column<int>(type: "int", nullable: false),
                Kind = table.Column<int>(type: "int", nullable: false),
                SourceType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                SourceId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                GrossTransactionAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                PlatformRevenueAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                IdempotencyKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                Provider = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: true),
                ProviderReference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                OriginalEntryId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PlatformRevenueLedgerEntries", x => x.Id);
                table.CheckConstraint("CK_PlatformRevenueLedger_Gross", "[GrossTransactionAmount] > 0");
                table.CheckConstraint("CK_PlatformRevenueLedger_Revenue", "[PlatformRevenueAmount] > 0 AND [PlatformRevenueAmount] <= [GrossTransactionAmount]");
            });

        migrationBuilder.CreateIndex("IX_PlatformRevenueLedgerEntries_IdempotencyKey",
            "PlatformRevenueLedgerEntries", "IdempotencyKey", unique: true);
        migrationBuilder.CreateIndex("IX_PlatformRevenueLedgerEntries_Category_Currency_CreatedAtUtc",
            "PlatformRevenueLedgerEntries", new[] { "Category", "Currency", "CreatedAtUtc" });
        migrationBuilder.CreateIndex("IX_PlatformRevenueLedgerEntries_SourceType_SourceId",
            "PlatformRevenueLedgerEntries", new[] { "SourceType", "SourceId" });
        migrationBuilder.CreateIndex("IX_PlatformRevenueLedgerEntries_OriginalEntryId",
            "PlatformRevenueLedgerEntries", "OriginalEntryId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable("PlatformRevenueLedgerEntries");
}
