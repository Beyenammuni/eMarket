using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace eMarket.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddNutriScoreInputs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "ContainsNonNutritiveSweeteners",
                table: "ProductNutritionProfiles",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "FruitVegetableLegumePercentage",
                table: "ProductNutritionProfiles",
                type: "decimal(5,2)",
                precision: 5,
                scale: 2,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ContainsNonNutritiveSweeteners",
                table: "ProductNutritionProfiles");

            migrationBuilder.DropColumn(
                name: "FruitVegetableLegumePercentage",
                table: "ProductNutritionProfiles");
        }
    }
}
