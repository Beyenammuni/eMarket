using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261227210000_AddSupplierPurchaseOrderEtaTracking")]
public sealed class AddSupplierPurchaseOrderEtaTracking : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "ExpectedArrivalAtUtc",
            table: "SupplierPurchaseOrders",
            type: "datetime2",
            nullable: true);

        migrationBuilder.AddColumn<DateTime>(
            name: "SupplierCommittedArrivalAtUtc",
            table: "SupplierPurchaseOrders",
            type: "datetime2",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "EtaRevision",
            table: "SupplierPurchaseOrders",
            type: "int",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.Sql(
            "UPDATE po SET [ExpectedArrivalAtUtc] = DATEADD(day, offer.[LeadTimeDays], po.[CreatedAtUtc]) " +
            "FROM [SupplierPurchaseOrders] po " +
            "INNER JOIN [ProducerSupplyOffers] offer ON offer.[Id] = po.[SupplyOfferId] " +
            "WHERE po.[ExpectedArrivalAtUtc] IS NULL; " +
            "UPDATE [SupplierPurchaseOrders] SET [ExpectedArrivalAtUtc] = [CreatedAtUtc] " +
            "WHERE [ExpectedArrivalAtUtc] IS NULL;");

        migrationBuilder.AlterColumn<DateTime>(
            name: "ExpectedArrivalAtUtc",
            table: "SupplierPurchaseOrders",
            type: "datetime2",
            nullable: false,
            oldClrType: typeof(DateTime),
            oldType: "datetime2",
            oldNullable: true);

        migrationBuilder.CreateTable(
            name: "SupplierPurchaseOrderEtaRevisions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                SupplierPurchaseOrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RevisionNumber = table.Column<int>(type: "int", nullable: false),
                PreviousCommittedArrivalAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                CommittedArrivalAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                ChangedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                Reason = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                ChangedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_SupplierPurchaseOrderEtaRevisions", x => x.Id);
                table.CheckConstraint(
                    "CK_SupplierPurchaseOrderEtaRevisions_RevisionNumber",
                    "[RevisionNumber] > 0");
                table.ForeignKey(
                    name: "FK_SupplierPurchaseOrderEtaRevisions_SupplierPurchaseOrders_SupplierPurchaseOrderId",
                    column: x => x.SupplierPurchaseOrderId,
                    principalTable: "SupplierPurchaseOrders",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_SupplierPurchaseOrderEtaRevisions_Users_ChangedByUserId",
                    column: x => x.ChangedByUserId,
                    principalTable: "Users",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_SupplierPurchaseOrderEtaRevisions_SupplierPurchaseOrderId_RevisionNumber",
            table: "SupplierPurchaseOrderEtaRevisions",
            columns: new[] { "SupplierPurchaseOrderId", "RevisionNumber" },
            unique: true);
        migrationBuilder.CreateIndex(
            name: "IX_SupplierPurchaseOrderEtaRevisions_SupplierPurchaseOrderId_ChangedAtUtc",
            table: "SupplierPurchaseOrderEtaRevisions",
            columns: new[] { "SupplierPurchaseOrderId", "ChangedAtUtc" });
        migrationBuilder.CreateIndex(
            name: "IX_SupplierPurchaseOrderEtaRevisions_ChangedByUserId",
            table: "SupplierPurchaseOrderEtaRevisions",
            column: "ChangedByUserId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(name: "SupplierPurchaseOrderEtaRevisions");
        migrationBuilder.DropColumn(name: "ExpectedArrivalAtUtc", table: "SupplierPurchaseOrders");
        migrationBuilder.DropColumn(name: "SupplierCommittedArrivalAtUtc", table: "SupplierPurchaseOrders");
        migrationBuilder.DropColumn(name: "EtaRevision", table: "SupplierPurchaseOrders");
    }
}
