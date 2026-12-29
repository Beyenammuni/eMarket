using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261229180000_AddTokenSessions")]
public sealed class AddTokenSessions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Pre-migration credentials have no verified family and require a fresh login.
        migrationBuilder.AddColumn<Guid>("SessionId", "RefreshTokens", nullable: true);
        migrationBuilder.AddColumn<DateTime>("SessionRevokedAt", "RefreshTokens", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn("SessionRevokedAt", "RefreshTokens");
        migrationBuilder.DropColumn("SessionId", "RefreshTokens");
    }
}
