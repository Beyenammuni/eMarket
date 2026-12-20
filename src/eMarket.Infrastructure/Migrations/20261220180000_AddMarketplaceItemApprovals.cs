using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261220180000_AddMarketplaceItemApprovals")]
public sealed class AddMarketplaceItemApprovals : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "MarketplaceItemApprovals",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ItemId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                PaymentTransactionId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                ConversationId = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                AttemptCount = table.Column<int>(type: "int", nullable: false),
                LastError = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MarketplaceItemApprovals", x => x.Id);
                table.CheckConstraint("CK_MarketplaceItemApprovals_AttemptCount", "[AttemptCount] >= 0");
                table.ForeignKey(
                    name: "FK_MarketplaceItemApprovals_Payments_PaymentId",
                    column: x => x.PaymentId,
                    principalTable: "Payments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MarketplaceItemApprovals_PaymentTransactionId",
            table: "MarketplaceItemApprovals",
            column: "PaymentTransactionId",
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_MarketplaceItemApprovals_Status_CreatedAtUtc",
            table: "MarketplaceItemApprovals",
            columns: new[] { "Status", "CreatedAtUtc" });
        migrationBuilder.CreateIndex(
            name: "IX_MarketplaceItemApprovals_PaymentId",
            table: "MarketplaceItemApprovals",
            column: "PaymentId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable("MarketplaceItemApprovals");
}
