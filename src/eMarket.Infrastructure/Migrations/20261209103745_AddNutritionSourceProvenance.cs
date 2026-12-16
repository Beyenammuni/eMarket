using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace eMarket.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddNutritionSourceProvenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LastImportedAtUtc",
                table: "ProductNutritionProfiles",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceProductId",
                table: "ProductNutritionProfiles",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SourceRetrievedAtUtc",
                table: "ProductNutritionProfiles",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SourceUrl",
                table: "ProductNutritionProfiles",
                type: "nvarchar(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LastImportedAtUtc",
                table: "ProductNutritionProfiles");

            migrationBuilder.DropColumn(
                name: "SourceProductId",
                table: "ProductNutritionProfiles");

            migrationBuilder.DropColumn(
                name: "SourceRetrievedAtUtc",
                table: "ProductNutritionProfiles");

            migrationBuilder.DropColumn(
                name: "SourceUrl",
                table: "ProductNutritionProfiles");
        }
    }
}
