using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261224120000_AddInventoryLotCost")]
public sealed class AddInventoryLotCost : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<decimal>(
            name: "UnitCost",
            table: "InventoryLots",
            type: "decimal(18,2)",
            precision: 18,
            scale: 2,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "CostCurrency",
            table: "InventoryLots",
            type: "nvarchar(3)",
            maxLength: 3,
            nullable: true);

        migrationBuilder.AddCheckConstraint(
            name: "CK_InventoryLots_Cost",
            table: "InventoryLots",
            sql: "([UnitCost] IS NULL AND [CostCurrency] IS NULL) OR ([UnitCost] >= 0 AND [CostCurrency] IS NOT NULL AND LEN([CostCurrency]) = 3)");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_InventoryLots_Cost",
            table: "InventoryLots");

        migrationBuilder.DropColumn(name: "UnitCost", table: "InventoryLots");
        migrationBuilder.DropColumn(name: "CostCurrency", table: "InventoryLots");
    }
}
