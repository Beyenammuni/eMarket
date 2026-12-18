using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261218235000_AddPaymentRefunds")]
public sealed class AddPaymentRefunds : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "PaymentRefunds",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                PlatformCommissionReversalAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                IdempotencyKey = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                Status = table.Column<int>(type: "int", nullable: false),
                ProviderReference = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                ErrorCode = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                CompletedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PaymentRefunds", x => x.Id);
                table.CheckConstraint("CK_PaymentRefunds_Amount", "[Amount] > 0");
                table.CheckConstraint("CK_PaymentRefunds_CommissionReversal", "[PlatformCommissionReversalAmount] >= 0 AND [PlatformCommissionReversalAmount] <= [Amount]");
                table.ForeignKey("FK_PaymentRefunds_Payments_PaymentId",
                    x => x.PaymentId, "Payments", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("IX_PaymentRefunds_IdempotencyKey",
            "PaymentRefunds", "IdempotencyKey", unique: true);
        migrationBuilder.CreateIndex("IX_PaymentRefunds_PaymentId_Status",
            "PaymentRefunds", new[] { "PaymentId", "Status" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable("PaymentRefunds");
}
