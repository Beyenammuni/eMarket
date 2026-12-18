using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261218184500_AddB2BCommissionPolicies")]
public sealed class AddB2BCommissionPolicies : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "B2BCommissionPolicies",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Rate = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                CreatedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                EffectiveFromUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                IsActive = table.Column<bool>(type: "bit", nullable: false),
                RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_B2BCommissionPolicies", x => x.Id);
                table.CheckConstraint("CK_B2BCommissionPolicies_Rate", "[Rate] >= 0 AND [Rate] <= 100");
                table.ForeignKey("FK_B2BCommissionPolicies_Users_CreatedByUserId",
                    x => x.CreatedByUserId, "Users", "Id", onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex("IX_B2BCommissionPolicies_IsActive",
            "B2BCommissionPolicies", "IsActive", unique: true, filter: "[IsActive] = 1");
        migrationBuilder.CreateIndex("IX_B2BCommissionPolicies_EffectiveFromUtc",
            "B2BCommissionPolicies", "EffectiveFromUtc");
        migrationBuilder.CreateIndex("IX_B2BCommissionPolicies_CreatedByUserId",
            "B2BCommissionPolicies", "CreatedByUserId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable("B2BCommissionPolicies");
}
