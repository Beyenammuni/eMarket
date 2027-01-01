using System;
using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace eMarket.Infrastructure.Migrations
{
    /// <inheritdoc />
    [DbContext(typeof(AppDbContext))]
    [Migration("20261231131300_AddFinancialStorageIntegrity")]
    public sealed class AddFinancialStorageIntegrity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PaymentRefundId",
                table: "PlatformRevenueLedgerEntries",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AllocationId",
                table: "PaymentRefunds",
                type: "uniqueidentifier",
                nullable: true);

            migrationBuilder.AddColumn<short>(
                name: "FingerprintVersion",
                table: "PaymentRefunds",
                type: "smallint",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequestFingerprint",
                table: "PaymentRefunds",
                type: "varchar(64)",
                unicode: false,
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PaymentAllocations",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    OrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    OrderItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    PurchaseOrderId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    BusinessId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    ProviderBasketItemId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    GrossAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    OriginalCommissionRate = table.Column<decimal>(type: "decimal(5,2)", precision: 5, scale: 2, nullable: false),
                    CommissionAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    SellerAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    Currency = table.Column<string>(type: "nvarchar(3)", maxLength: 3, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentAllocations", x => x.Id);
                    table.UniqueConstraint("AK_PaymentAllocations_PaymentId_Id", x => new { x.PaymentId, x.Id });
                    table.CheckConstraint("CK_PaymentAllocations_Balance", "[OriginalCommissionRate] BETWEEN 0 AND 100 AND [CommissionAmount] >= 0 AND [SellerAmount] >= 0 AND [GrossAmount] = [CommissionAmount] + [SellerAmount]");
                    table.CheckConstraint("CK_PaymentAllocations_Reference", "([OrderId] IS NOT NULL AND [PurchaseOrderId] IS NULL AND ([OrderItemId] IS NOT NULL OR [ProviderBasketItemId] = [OrderId])) OR ([OrderId] IS NULL AND [OrderItemId] IS NULL AND [PurchaseOrderId] IS NOT NULL)");
                    table.ForeignKey(
                        name: "FK_PaymentAllocations_Payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "Payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformRevenueLedgerEntries_PaymentRefundId",
                table: "PlatformRevenueLedgerEntries",
                column: "PaymentRefundId",
                unique: true,
                filter: "[PaymentRefundId] IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "CK_PlatformRevenueLedger_Refund",
                table: "PlatformRevenueLedgerEntries",
                sql: "[PaymentRefundId] IS NULL OR ([Kind] = 2 AND [OriginalEntryId] IS NOT NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_AllocationId",
                table: "PaymentRefunds",
                column: "AllocationId",
                unique: true,
                filter: "[AllocationId] IS NOT NULL AND [Status] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentRefunds_PaymentId_AllocationId",
                table: "PaymentRefunds",
                columns: new[] { "PaymentId", "AllocationId" });

            migrationBuilder.AddCheckConstraint(
                name: "CK_PaymentRefunds_Allocation",
                table: "PaymentRefunds",
                sql: "([AllocationId] IS NULL AND [FingerprintVersion] IS NULL AND [RequestFingerprint] IS NULL) OR ([AllocationId] IS NOT NULL AND [FingerprintVersion] IS NOT NULL AND [FingerprintVersion] = 1 AND [RequestFingerprint] IS NOT NULL AND LEN([RequestFingerprint]) = 64 AND [Status] IN (1,2,3))");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_PaymentId_OrderId",
                table: "PaymentAllocations",
                columns: new[] { "PaymentId", "OrderId" },
                unique: true,
                filter: "[OrderId] IS NOT NULL AND [OrderItemId] IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_PaymentId_OrderId_OrderItemId",
                table: "PaymentAllocations",
                columns: new[] { "PaymentId", "OrderId", "OrderItemId" },
                unique: true,
                filter: "[OrderItemId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAllocations_PaymentId_PurchaseOrderId",
                table: "PaymentAllocations",
                columns: new[] { "PaymentId", "PurchaseOrderId" },
                unique: true,
                filter: "[PurchaseOrderId] IS NOT NULL");

            migrationBuilder.AddForeignKey(
                name: "FK_PaymentRefunds_PaymentAllocations_PaymentId_AllocationId",
                table: "PaymentRefunds",
                columns: new[] { "PaymentId", "AllocationId" },
                principalTable: "PaymentAllocations",
                principalColumns: new[] { "PaymentId", "Id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_PlatformRevenueLedgerEntries_PaymentRefunds_PaymentRefundId",
                table: "PlatformRevenueLedgerEntries",
                column: "PaymentRefundId",
                principalTable: "PaymentRefunds",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // No inferred links for historical rows. Reconcile from original provider and ledger evidence.
            CreateTrigger(migrationBuilder, """
                CREATE TRIGGER [TR_PaymentAllocations_Immutable] ON [PaymentAllocations]
                AFTER UPDATE, DELETE AS
                BEGIN
                    SET NOCOUNT ON;
                    IF EXISTS (SELECT 1 FROM deleted)
                        THROW 51000, 'Original payment allocations are immutable.', 1;
                END
                """);

            CreateTrigger(migrationBuilder, """
                CREATE TRIGGER [TR_PaymentRefunds_InsertClaim] ON [PaymentRefunds]
                INSTEAD OF INSERT AS
                BEGIN
                    SET NOCOUNT ON;

                    DECLARE @allocation uniqueidentifier;
                    DECLARE allocation_locks CURSOR LOCAL FAST_FORWARD FOR
                        SELECT DISTINCT AllocationId FROM inserted
                        WHERE AllocationId IS NOT NULL ORDER BY AllocationId;
                    OPEN allocation_locks;
                    FETCH NEXT FROM allocation_locks INTO @allocation;
                    WHILE @@FETCH_STATUS = 0
                    BEGIN
                        DECLARE @lock_result int;
                        DECLARE @lock_resource nvarchar(255);
                        SET @lock_resource = CONCAT(
                            N'PaymentAllocationRefund:',
                            CONVERT(varchar(36), @allocation));
                        EXEC @lock_result = sp_getapplock
                            @Resource = @lock_resource,
                            @LockMode = 'Exclusive',
                            @LockOwner = 'Transaction',
                            @DbPrincipal = 'public';
                        IF @lock_result < 0
                            THROW 51004, 'Could not acquire refund allocation lock.', 1;
                        FETCH NEXT FROM allocation_locks INTO @allocation;
                    END;
                    CLOSE allocation_locks;
                    DEALLOCATE allocation_locks;

                    INSERT INTO [PaymentRefunds]
                    ([Id], [PaymentId], [Amount], [PlatformCommissionReversalAmount],
                     [Currency], [IdempotencyKey], [Status], [ProviderReference],
                     [ProviderTransactionId], [ErrorCode], [CreatedAtUtc], [CompletedAtUtc],
                     [AllocationId], [FingerprintVersion], [RequestFingerprint])
                    SELECT [Id], [PaymentId], [Amount], [PlatformCommissionReversalAmount],
                           [Currency], [IdempotencyKey], [Status], [ProviderReference],
                           [ProviderTransactionId], [ErrorCode], [CreatedAtUtc], [CompletedAtUtc],
                           [AllocationId], [FingerprintVersion], [RequestFingerprint]
                    FROM inserted;
                END
                """);

            CreateTrigger(migrationBuilder, """
                CREATE TRIGGER [TR_PaymentRefunds_Capacity] ON [PaymentRefunds]
                AFTER INSERT, UPDATE, DELETE AS
                BEGIN
                    SET NOCOUNT ON;
                    IF EXISTS (
                        SELECT 1 FROM deleted d LEFT JOIN inserted i ON i.Id = d.Id
                        WHERE d.AllocationId IS NOT NULL AND
                            (i.AllocationId IS NULL OR i.AllocationId <> d.AllocationId OR
                             i.Amount <> d.Amount OR i.PlatformCommissionReversalAmount <> d.PlatformCommissionReversalAmount OR
                             i.RequestFingerprint <> d.RequestFingerprint OR i.IdempotencyKey <> d.IdempotencyKey OR
                             ISNULL(i.ProviderTransactionId, '') <> ISNULL(d.ProviderTransactionId, '') OR
                             i.Currency <> d.Currency OR (d.Status <> 1 AND i.Status <> d.Status)))
                        THROW 51001, 'Allocated refund history is immutable.', 1;

                    IF EXISTS (
                        SELECT 1 FROM inserted i JOIN PaymentAllocations a ON a.PaymentId = i.PaymentId
                        WHERE i.AllocationId IS NULL OR (a.Id = i.AllocationId AND
                            (i.Currency <> a.Currency OR
                             (a.OrderId IS NOT NULL AND NULLIF(TRIM(i.ProviderTransactionId), '') IS NULL) OR
                             (a.PurchaseOrderId IS NOT NULL AND i.ProviderTransactionId IS NOT NULL))))
                        THROW 51002, 'Refund allocation or transaction mismatch.', 1;

                    -- Serialize all capacity checks for an allocation before touching either
                    -- table. This gives concurrent direct SQL writers one lock order and
                    -- avoids the PaymentRefunds-index/PaymentAllocations lock cycle.
                    DECLARE @allocation uniqueidentifier;
                    DECLARE allocation_locks CURSOR LOCAL FAST_FORWARD FOR
                        SELECT DISTINCT AllocationId FROM inserted
                        WHERE AllocationId IS NOT NULL ORDER BY AllocationId;
                    OPEN allocation_locks;
                    FETCH NEXT FROM allocation_locks INTO @allocation;
                    WHILE @@FETCH_STATUS = 0
                    BEGIN
                        DECLARE @lock_result int;
                        DECLARE @lock_resource nvarchar(255);
                        SET @lock_resource = CONCAT(
                            N'PaymentAllocationRefund:',
                            CONVERT(varchar(36), @allocation));
                        EXEC @lock_result = sp_getapplock
                            @Resource = @lock_resource,
                            @LockMode = 'Exclusive', @LockOwner = 'Transaction', @DbPrincipal = 'public';
                        IF @lock_result < 0
                            THROW 51004, 'Could not acquire refund allocation lock.', 1;
                        FETCH NEXT FROM allocation_locks INTO @allocation;
                    END;
                    CLOSE allocation_locks;
                    DEALLOCATE allocation_locks;

                    IF EXISTS (
                        SELECT 1 FROM (SELECT DISTINCT PaymentId, AllocationId FROM inserted
                                       WHERE AllocationId IS NOT NULL) i
                        JOIN PaymentAllocations a WITH (UPDLOCK, HOLDLOCK)
                          ON a.PaymentId = i.PaymentId AND a.Id = i.AllocationId
                        CROSS APPLY (
                            SELECT SUM(r.Amount) AS Gross, SUM(r.PlatformCommissionReversalAmount) AS Commission
                            FROM PaymentRefunds r WITH (UPDLOCK, HOLDLOCK)
                            WHERE r.PaymentId = i.PaymentId AND r.AllocationId = i.AllocationId AND r.Status IN (1,2)
                        ) reserved
                        WHERE reserved.Gross > a.GrossAmount OR reserved.Commission > a.CommissionAmount)
                        THROW 51003, 'Refund exceeds allocation capacity.', 1;
                END
                """);
        }

        // CREATE TRIGGER must start a separate batch even inside an idempotent migration script.
        private static void CreateTrigger(MigrationBuilder builder, string sql) =>
            builder.Sql("EXEC(N'" + sql.Replace("'", "''") + "');");

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TRIGGER [TR_PaymentRefunds_Capacity];");
            migrationBuilder.Sql("DROP TRIGGER [TR_PaymentRefunds_InsertClaim];");
            migrationBuilder.Sql("DROP TRIGGER [TR_PaymentAllocations_Immutable];");
            migrationBuilder.DropForeignKey(
                name: "FK_PaymentRefunds_PaymentAllocations_PaymentId_AllocationId",
                table: "PaymentRefunds");

            migrationBuilder.DropForeignKey(
                name: "FK_PlatformRevenueLedgerEntries_PaymentRefunds_PaymentRefundId",
                table: "PlatformRevenueLedgerEntries");

            migrationBuilder.DropTable(
                name: "PaymentAllocations");

            migrationBuilder.DropIndex(
                name: "IX_PlatformRevenueLedgerEntries_PaymentRefundId",
                table: "PlatformRevenueLedgerEntries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PlatformRevenueLedger_Refund",
                table: "PlatformRevenueLedgerEntries");

            migrationBuilder.DropIndex(
                name: "IX_PaymentRefunds_AllocationId",
                table: "PaymentRefunds");

            migrationBuilder.DropIndex(
                name: "IX_PaymentRefunds_PaymentId_AllocationId",
                table: "PaymentRefunds");

            migrationBuilder.DropCheckConstraint(
                name: "CK_PaymentRefunds_Allocation",
                table: "PaymentRefunds");

            migrationBuilder.DropColumn(
                name: "PaymentRefundId",
                table: "PlatformRevenueLedgerEntries");

            migrationBuilder.DropColumn(
                name: "AllocationId",
                table: "PaymentRefunds");

            migrationBuilder.DropColumn(
                name: "FingerprintVersion",
                table: "PaymentRefunds");

            migrationBuilder.DropColumn(
                name: "RequestFingerprint",
                table: "PaymentRefunds");
        }
    }
}
