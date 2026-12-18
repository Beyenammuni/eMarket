using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261219110000_AddIyzicoSettlementReconciliation")]
public sealed class AddIyzicoSettlementReconciliation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "IyzicoSettlementBatches",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                FileName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                FileSha256 = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                NetAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                TotalMerchantPayoutAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                SettlementReferenceCode = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                BankReferenceCode = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                BankName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: true),
                SettlementDateUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                RowCount = table.Column<int>(type: "int", nullable: false),
                MatchedCount = table.Column<int>(type: "int", nullable: false),
                UnmatchedCount = table.Column<int>(type: "int", nullable: false),
                DiscrepancyCount = table.Column<int>(type: "int", nullable: false),
                ProviderReconciliationStatus = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                BankReconciliationStatus = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                BankStatementReference = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                BankStatementAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                BankStatementCurrency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: true),
                BankStatementDateUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                ImportedByUserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                ImportedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IyzicoSettlementBatches", x => x.Id);
                table.CheckConstraint("CK_IyzicoSettlementBatches_RowCounts",
                    "[RowCount] >= 0 AND [MatchedCount] >= 0 AND [UnmatchedCount] >= 0 AND [DiscrepancyCount] >= 0");
            });

        migrationBuilder.CreateTable(
            name: "IyzicoSettlementLines",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BatchId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                RowNumber = table.Column<int>(type: "int", nullable: false),
                TransactionDateUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                TransactionType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                TransactionStatus = table.Column<string>(type: "nvarchar(40)", maxLength: 40, nullable: true),
                PaymentTransactionId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                ProviderPaymentId = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                ConversationId = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false),
                Price = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                PaidPrice = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                IyzicoCommissionFee = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                SettlementAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                SubMerchantPayout = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                SettlementReferenceCode = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                SettlementDateUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                MatchStatus = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                MatchedPaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                MatchedSellerPlanPaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                MatchedRefundId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                ExpectedAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                DifferenceAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
                MatchNote = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_IyzicoSettlementLines", x => x.Id);
                table.CheckConstraint("CK_IyzicoSettlementLines_RowNumber", "[RowNumber] > 0");
                table.ForeignKey(
                    name: "FK_IyzicoSettlementLines_IyzicoSettlementBatches_BatchId",
                    column: x => x.BatchId,
                    principalTable: "IyzicoSettlementBatches",
                    principalColumn: "Id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex("IX_IyzicoSettlementBatches_FileSha256", "IyzicoSettlementBatches", "FileSha256", unique: true);
        migrationBuilder.CreateIndex("IX_IyzicoSettlementBatches_BankReferenceCode", "IyzicoSettlementBatches", "BankReferenceCode");
        migrationBuilder.CreateIndex("IX_IyzicoSettlementBatches_ImportedAtUtc", "IyzicoSettlementBatches", "ImportedAtUtc");
        migrationBuilder.CreateIndex("IX_IyzicoSettlementLines_BatchId_RowNumber", "IyzicoSettlementLines", new[] { "BatchId", "RowNumber" }, unique: true);
        migrationBuilder.CreateIndex("IX_IyzicoSettlementLines_PaymentTransactionId", "IyzicoSettlementLines", "PaymentTransactionId");
        migrationBuilder.CreateIndex("IX_IyzicoSettlementLines_ConversationId", "IyzicoSettlementLines", "ConversationId");
        migrationBuilder.CreateIndex("IX_IyzicoSettlementLines_MatchedPaymentId", "IyzicoSettlementLines", "MatchedPaymentId");
        migrationBuilder.CreateIndex("IX_IyzicoSettlementLines_MatchedSellerPlanPaymentId", "IyzicoSettlementLines", "MatchedSellerPlanPaymentId");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("IyzicoSettlementLines");
        migrationBuilder.DropTable("IyzicoSettlementBatches");
    }
}
