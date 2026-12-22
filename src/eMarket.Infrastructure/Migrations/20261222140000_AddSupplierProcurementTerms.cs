using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261222140000_AddSupplierProcurementTerms")]
public sealed class AddSupplierProcurementTerms : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(name: "MinimumOrderQuantity", table: "ProducerSupplyOffers", type: "int", nullable: true);
        migrationBuilder.AddColumn<int>(name: "OrderMultipleUnits", table: "ProducerSupplyOffers", type: "int", nullable: true);
        migrationBuilder.AddCheckConstraint(name: "CK_ProducerSupplyOffers_ProcurementTerms", table: "ProducerSupplyOffers", sql: "([MinimumOrderQuantity] IS NULL OR [MinimumOrderQuantity] > 0) AND ([OrderMultipleUnits] IS NULL OR [OrderMultipleUnits] > 0)");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(name: "CK_ProducerSupplyOffers_ProcurementTerms", table: "ProducerSupplyOffers");
        migrationBuilder.DropColumn(name: "MinimumOrderQuantity", table: "ProducerSupplyOffers");
        migrationBuilder.DropColumn(name: "OrderMultipleUnits", table: "ProducerSupplyOffers");
    }
}
