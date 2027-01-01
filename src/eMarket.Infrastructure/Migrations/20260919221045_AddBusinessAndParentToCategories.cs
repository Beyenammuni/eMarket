using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace eMarket.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddBusinessAndParentToCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // This historical migration originally cleared the catalog before introducing
            // tenant ownership. Keep its ID and final schema, but never erase legacy rows.
            // EF's normal transaction (also in its idempotent script) is required.
            migrationBuilder.Sql("""

                IF @@TRANCOUNT = 0
                BEGIN
                    ;THROW 51050, 'Category ownership migration requires a transaction.', 1;
                END;

                SET XACT_ABORT ON;

                IF COL_LENGTH(N'dbo.Categories', N'BusinessId') IS NOT NULL
                    OR COL_LENGTH(N'dbo.Categories', N'ParentCategoryId') IS NOT NULL
                BEGIN
                    ;THROW 51051, 'Category schema and migration history disagree; reconcile before migration.', 1;
                END;

                DECLARE @LockedRows bigint;
                SELECT @LockedRows = COUNT_BIG(*) FROM [dbo].[Businesses] WITH (TABLOCKX, HOLDLOCK);
                SELECT @LockedRows = COUNT_BIG(*) FROM [dbo].[Categories] WITH (TABLOCKX, HOLDLOCK);
                SELECT @LockedRows = COUNT_BIG(*) FROM [dbo].[Products] WITH (TABLOCKX, HOLDLOCK);
                SELECT @LockedRows = COUNT_BIG(*) FROM [dbo].[Subscriptions] WITH (TABLOCKX, HOLDLOCK);
                SELECT @LockedRows = COUNT_BIG(*) FROM [dbo].[SubscriptionItems] WITH (TABLOCKX, HOLDLOCK);

                IF EXISTS (
                    SELECT 1
                    FROM [dbo].[Products] AS p
                    LEFT JOIN [dbo].[Businesses] AS b ON b.[Id] = p.[BusinessId]
                    LEFT JOIN [dbo].[Categories] AS c ON c.[Id] = p.[CategoryId]
                    WHERE p.[BusinessId] = '00000000-0000-0000-0000-000000000000'
                       OR b.[Id] IS NULL OR c.[Id] IS NULL
                )
                BEGIN
                    ;THROW 51052, 'A product has no valid business or category; verify legacy ownership.', 1;
                END;

                IF EXISTS (
                    SELECT 1
                    FROM [dbo].[SubscriptionItems] AS si
                    LEFT JOIN [dbo].[Products] AS p ON p.[Id] = si.[ProductId]
                    LEFT JOIN [dbo].[Subscriptions] AS s ON s.[Id] = si.[SubscriptionId]
                    WHERE p.[Id] IS NULL
                       OR (
                           si.[SubscriptionId] IS NOT NULL
                           AND (
                               s.[Id] IS NULL
                               OR s.[BusinessId] IS NULL
                               OR s.[BusinessId] <> p.[BusinessId]
                           )
                       )
                )
                BEGIN
                    ;THROW 51053, 'A subscription item has missing or conflicting ownership; verify legacy relationships.', 1;
                END;

                IF @@TRANCOUNT = 0
                    THROW 51050, 'Category ownership migration requires a transaction.', 1;
                SET XACT_ABORT ON;

                -- A partially applied/manual schema is not a supported legacy schema.
                IF COL_LENGTH(N'dbo.Categories', N'BusinessId') IS NOT NULL
                    OR COL_LENGTH(N'dbo.Categories', N'ParentCategoryId') IS NOT NULL
                    THROW 51051, 'Category schema and migration history disagree; reconcile before migration.', 1;

                -- Hold ownership evidence stable through validation, backfill and DDL.
                -- Run with application writes stopped, in a maintenance window.
                DECLARE @LockedRows bigint;
                SELECT @LockedRows = COUNT_BIG(*) FROM [dbo].[Businesses] WITH (TABLOCKX, HOLDLOCK);
                SELECT @LockedRows = COUNT_BIG(*) FROM [dbo].[Categories] WITH (TABLOCKX, HOLDLOCK);
                SELECT @LockedRows = COUNT_BIG(*) FROM [dbo].[Products] WITH (TABLOCKX, HOLDLOCK);
                SELECT @LockedRows = COUNT_BIG(*) FROM [dbo].[Subscriptions] WITH (TABLOCKX, HOLDLOCK);
                SELECT @LockedRows = COUNT_BIG(*) FROM [dbo].[SubscriptionItems] WITH (TABLOCKX, HOLDLOCK);

                -- Products are the ownership evidence; a zero/missing BusinessId is not evidence.
                IF EXISTS (
                    SELECT 1
                    FROM [dbo].[Products] AS p
                    LEFT JOIN [dbo].[Businesses] AS b ON b.[Id] = p.[BusinessId]
                    LEFT JOIN [dbo].[Categories] AS c ON c.[Id] = p.[CategoryId]
                    WHERE p.[BusinessId] = '00000000-0000-0000-0000-000000000000'
                       OR b.[Id] IS NULL OR c.[Id] IS NULL
                )
                    THROW 51052, 'A product has no valid business or category; verify legacy ownership.', 1;

                -- A linked subscription must corroborate its product's owner.
                -- The legacy SubscriptionId is nullable; detached items do not supply ownership evidence.
                IF EXISTS (
                    SELECT 1
                    FROM [dbo].[SubscriptionItems] AS si
                    LEFT JOIN [dbo].[Products] AS p ON p.[Id] = si.[ProductId]
                    LEFT JOIN [dbo].[Subscriptions] AS s ON s.[Id] = si.[SubscriptionId]
                    WHERE p.[Id] IS NULL
                       OR (si.[SubscriptionId] IS NOT NULL
                           AND (s.[Id] IS NULL OR s.[BusinessId] <> p.[BusinessId]))
                )
                    THROW 51053, 'A subscription item has missing or conflicting ownership; verify legacy relationships.', 1;

                -- Exactly one distinct verified business is required per category.
                -- Categories with no products and categories shared by businesses require
                -- operator-approved remediation, not an arbitrary tenant assignment.
                IF EXISTS (
                    SELECT c.[Id]
                    FROM [dbo].[Categories] AS c
                    LEFT JOIN [dbo].[Products] AS p ON p.[CategoryId] = c.[Id]
                    GROUP BY c.[Id]
                    HAVING COUNT(DISTINCT p.[BusinessId]) <> 1
                )
                BEGIN
                    ;THROW 51054, 'A category has no proven owner or multiple owners; resolve ownership before migration.', 1;
                END;
                    THROW 51054, 'A category has no proven owner or multiple owners; resolve ownership before migration.', 1;

                ALTER TABLE [dbo].[Categories]
                    ADD [BusinessId] uniqueidentifier NULL, [ParentCategoryId] uniqueidentifier NULL;

                -- The legacy model had no parent relationship; existing categories are roots.
                -- Compile the backfill and dependent DDL after the columns exist, including
                -- when SQL Server executes the generated idempotent script as one batch.
                EXEC sys.sp_executesql N'
                    UPDATE c SET [BusinessId] = owner.[BusinessId]
                    FROM [dbo].[Categories] AS c
                    INNER JOIN (
                        SELECT DISTINCT [CategoryId], [BusinessId] FROM [dbo].[Products]
                    ) AS owner ON owner.[CategoryId] = c.[Id];

                    IF EXISTS (SELECT 1 FROM [dbo].[Categories] WHERE [BusinessId] IS NULL)
                    BEGIN
                        ;THROW 51055, ''Category ownership backfill was incomplete.'', 1;
                    END;
                        THROW 51055, ''Category ownership backfill was incomplete.'', 1;

                    ALTER TABLE [dbo].[Categories] ALTER COLUMN [BusinessId] uniqueidentifier NOT NULL;
                    CREATE INDEX [IX_Categories_ParentCategoryId] ON [dbo].[Categories] ([ParentCategoryId]);
                    ALTER TABLE [dbo].[Categories] WITH CHECK
                        ADD CONSTRAINT [FK_Categories_Categories_ParentCategoryId]
                        FOREIGN KEY ([ParentCategoryId]) REFERENCES [dbo].[Categories] ([Id]);
                ';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Categories_Categories_ParentCategoryId",
                table: "Categories");

            migrationBuilder.DropIndex(
                name: "IX_Categories_ParentCategoryId",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "BusinessId",
                table: "Categories");

            migrationBuilder.DropColumn(
                name: "ParentCategoryId",
                table: "Categories");
        }
    }
}
