using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace eMarket.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddProductAllergenProvenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Source",
                table: "ProductAllergens",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: false,
                defaultValue: "Legacy/unknown");

            migrationBuilder.AddColumn<string>(
                name: "SourceTag",
                table: "ProductAllergens",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Source",
                table: "ProductAllergens");

            migrationBuilder.DropColumn(
                name: "SourceTag",
                table: "ProductAllergens");
        }
    }
}
