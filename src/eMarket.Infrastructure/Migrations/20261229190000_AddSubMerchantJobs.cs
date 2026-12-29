using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261229190000_AddSubMerchantJobs")]
public sealed class AddSubMerchantJobs : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("SubMerchantJobs", table => new
        {
            BusinessId = table.Column<Guid>(nullable: false),
            Attempts = table.Column<int>(nullable: false),
            Dispatched = table.Column<bool>(nullable: false),
            LastFailure = table.Column<string>(maxLength: 100, nullable: true),
            NextAttemptUtc = table.Column<DateTime>(nullable: true),
            Version = table.Column<Guid>(nullable: false)
        }, constraints: table => table.PrimaryKey("PK_SubMerchantJobs", x => x.BusinessId));
        migrationBuilder.CreateIndex("IX_SubMerchantJobs_NextAttemptUtc","SubMerchantJobs","NextAttemptUtc");
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("SubMerchantJobs");
}
