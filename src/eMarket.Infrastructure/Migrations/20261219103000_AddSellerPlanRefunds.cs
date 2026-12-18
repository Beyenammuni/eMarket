using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261219103000_AddSellerPlanRefunds")]
public sealed class AddSellerPlanRefunds : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "SellerPlanRefunds",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SellerPlanPaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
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
                table.PrimaryKey("PK_SellerPlanRefunds", x => x.Id);
                table.CheckConstraint("CK_SellerPlanRefunds_Amount", "[Amount] > 0");
                table.ForeignKey(
                    name: "FK_SellerPlanRefunds_SellerPlanPayments_SellerPlanPaymentId",
                    column: x => x.SellerPlanPaymentId,
                    principalTable: "SellerPlanPayments",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SellerPlanRefunds_IdempotencyKey",
            table: "SellerPlanRefunds",
            column: "IdempotencyKey",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_SellerPlanRefunds_SellerPlanPaymentId_Status",
            table: "SellerPlanRefunds",
            columns: new[] { "SellerPlanPaymentId", "Status" });
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable("SellerPlanRefunds");
}
