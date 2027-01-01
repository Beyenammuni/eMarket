using eMarket.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace eMarket.Infrastructure.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20270101000000_RepairSupplierPurchaseOrderDestinationBranchIndex")]
public sealed class RepairSupplierPurchaseOrderDestinationBranchIndex : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF OBJECT_ID(N'[dbo].[SupplierPurchaseOrders]', N'U') IS NULL
                THROW 51000, 'SupplierPurchaseOrders table does not exist.', 1;

            DECLARE @IndexId int = (
                SELECT [index_id]
                FROM sys.indexes
                WHERE [object_id] = OBJECT_ID(N'[dbo].[SupplierPurchaseOrders]')
                  AND [name] = N'IX_SupplierPurchaseOrders_DestinationBranchId'
            );

            IF @IndexId IS NULL
            BEGIN
                CREATE NONCLUSTERED INDEX [IX_SupplierPurchaseOrders_DestinationBranchId]
                    ON [dbo].[SupplierPurchaseOrders] ([DestinationBranchId] ASC);
            END
            ELSE IF
                EXISTS (
                    SELECT 1
                    FROM sys.indexes
                    WHERE [object_id] = OBJECT_ID(N'[dbo].[SupplierPurchaseOrders]')
                      AND [index_id] = @IndexId
                      AND ([is_unique] = 1 OR [has_filter] = 1 OR [is_disabled] = 1 OR [type] <> 2)
                )
                OR (
                    SELECT COUNT(*)
                    FROM sys.index_columns
                    WHERE [object_id] = OBJECT_ID(N'[dbo].[SupplierPurchaseOrders]')
                      AND [index_id] = @IndexId
                ) <> 1
                OR NOT EXISTS (
                    SELECT 1
                    FROM sys.index_columns AS ic
                    INNER JOIN sys.columns AS c
                        ON c.[object_id] = ic.[object_id]
                       AND c.[column_id] = ic.[column_id]
                    WHERE ic.[object_id] = OBJECT_ID(N'[dbo].[SupplierPurchaseOrders]')
                      AND ic.[index_id] = @IndexId
                      AND ic.[key_ordinal] = 1
                      AND ic.[is_included_column] = 0
                      AND ic.[is_descending_key] = 0
                      AND c.[name] = N'DestinationBranchId'
                )
            BEGIN
                THROW 51001, 'IX_SupplierPurchaseOrders_DestinationBranchId exists with an unexpected definition.', 1;
            END;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (
                SELECT 1
                FROM sys.indexes
                WHERE [object_id] = OBJECT_ID(N'[dbo].[SupplierPurchaseOrders]')
                  AND [name] = N'IX_SupplierPurchaseOrders_DestinationBranchId'
            )
            BEGIN
                DROP INDEX [IX_SupplierPurchaseOrders_DestinationBranchId]
                    ON [dbo].[SupplierPurchaseOrders];
            END;
            """);
    }
}
