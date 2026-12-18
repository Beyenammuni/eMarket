using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261219100000_AddProviderTransactionReferences")]
public sealed class AddProviderTransactionReferences : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "ProviderTransactionsJson",
            table: "Payments",
            type: "nvarchar(max)",
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "ProviderTransactionId",
            table: "PaymentRefunds",
            type: "nvarchar(100)",
            maxLength: 100,
            nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ProviderTransactionsJson",
            table: "Payments");

        migrationBuilder.DropColumn(
            name: "ProviderTransactionId",
            table: "PaymentRefunds");
    }
}
