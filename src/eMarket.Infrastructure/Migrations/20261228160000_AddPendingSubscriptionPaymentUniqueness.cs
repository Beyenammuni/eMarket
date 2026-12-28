using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261228160000_AddPendingSubscriptionPaymentUniqueness")]
public sealed class AddPendingSubscriptionPaymentUniqueness : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        // Do not delete or rewrite payment history. Abort safely if existing
        // data already contains multiple pending attempts for one subscription.
        migrationBuilder.Sql("""
            IF EXISTS (
                SELECT [SubscriptionId]
                FROM [Payments]
                WHERE [SubscriptionId] IS NOT NULL AND [Status] = 1
                GROUP BY [SubscriptionId]
                HAVING COUNT_BIG(*) > 1
            )
            BEGIN
                THROW 51000,
                    'Cannot enforce one pending payment per subscription: duplicate pending attempts require manual reconciliation.',
                    1;
            END;
            """);

        migrationBuilder.CreateIndex(
            name: "IX_Payments_SubscriptionId_Pending",
            table: "Payments",
            column: "SubscriptionId",
            unique: true,
            filter: "[SubscriptionId] IS NOT NULL AND [Status] = 1");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_Payments_SubscriptionId_Pending",
            table: "Payments");
    }
}
