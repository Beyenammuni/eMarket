using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227170000_PersistProductOptionsOnCartAndOrders")]
public sealed class PersistProductOptionsOnCartAndOrders : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "SelectedOptionsJson",
            table: "CartItems",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: "[]");

        migrationBuilder.AddColumn<string>(
            name: "SelectedOptionsJson",
            table: "OrderItems",
            type: "nvarchar(max)",
            nullable: false,
            defaultValue: "[]");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "SelectedOptionsJson",
            table: "CartItems");

        migrationBuilder.DropColumn(
            name: "SelectedOptionsJson",
            table: "OrderItems");
    }
}