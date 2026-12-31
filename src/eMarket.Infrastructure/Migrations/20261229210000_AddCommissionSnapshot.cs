using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261229210000_AddCommissionSnapshot")]
public sealed class AddCommissionSnapshot : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>("CommissionSnapshotJson", "Payments", type: "nvarchar(max)", nullable: true);
        migrationBuilder.AddColumn<DateTime>("CommissionSnapshotCreatedAtUtc", "Payments", type: "datetime2", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("CommissionSnapshotJson", "Payments");
        migrationBuilder.DropColumn("CommissionSnapshotCreatedAtUtc", "Payments");
    }
}
