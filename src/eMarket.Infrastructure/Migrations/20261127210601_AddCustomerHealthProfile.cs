using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace eMarket.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddCustomerHealthProfile : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CustomerHealthProfiles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    HasActiveConsent = table.Column<bool>(type: "bit", nullable: false),
                    ConsentVersion = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: true),
                    ConsentGrantedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ConsentRevokedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DietaryPreferences = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    NutritionGoals = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerHealthProfiles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerHealthProfiles_Users_Id",
                        column: x => x.Id,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CustomerHealthProfileAllergies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Allergen = table.Column<int>(type: "int", nullable: false),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CustomerHealthProfileAllergies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CustomerHealthProfileAllergies_CustomerHealthProfiles_UserId",
                        column: x => x.UserId,
                        principalTable: "CustomerHealthProfiles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CustomerHealthProfileAllergies_UserId_Allergen",
                table: "CustomerHealthProfileAllergies",
                columns: new[] { "UserId", "Allergen" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CustomerHealthProfileAllergies");

            migrationBuilder.DropTable(
                name: "CustomerHealthProfiles");
        }
    }
}
