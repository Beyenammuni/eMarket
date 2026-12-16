using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace eMarket.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddProductPackageMeasurements : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PackageEdibleFraction",
                table: "Products",
                type: "decimal(5,4)",
                precision: 5,
                scale: 4,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PackageNetAmount",
                table: "Products",
                type: "decimal(12,3)",
                precision: 12,
                scale: 3,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PackageUnit",
                table: "Products",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "PackageUnitsPerPackage",
                table: "Products",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PackageEdibleFraction",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PackageNetAmount",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PackageUnit",
                table: "Products");

            migrationBuilder.DropColumn(
                name: "PackageUnitsPerPackage",
                table: "Products");
        }
    }
}
