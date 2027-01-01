# Safe category/business migration repair

**Scope:** `Beyenammuni/eMarket`, branch `fix/safe-category-business-migration`, base `c0cb8f1052d04936a6e342db5f27fb612fb16a39`. SQL Server and EF Core 10. No MonsterASP connection or deployment is part of this change.

## Root cause and evidence

The original `20260919221045_AddBusinessAndParentToCategories.Up()` removed every subscription item, product and category, in dependent-to-principal order, before introducing required category ownership. No ownership backfill was attempted. The source has no justification for the deletion; the likely reason (inference from the schema diff) was to avoid assigning the newly required BusinessId to formerly global categories.

| Source | Relevant evidence |
|---|---|
| `20260726203022_InitialCreate` | Categories contained Id, Name, Status and CreatedAt; no owner or parent. Products had required CategoryId with restrictive FK. |
| `20260802141513_AddBusinessModule` | Businesses acquired their own primary key. |
| `20260808202326_AddProductBusinessImageFields` | Products received required BusinessId with an all-zero GUID default; **no** FK to Businesses. Invalid legacy product ownership is therefore possible. |
| `20260908203826_AddSubscription` | Subscription.BusinessId is a required FK to Businesses. SubscriptionItems.ProductId is a required restrictive FK to Products; SubscriptionId is nullable and has a FK to Subscriptions. |
| `20260914204658_AddIyzicoMerchantFields` | Immediate predecessor of the category migration. No category owner or parent column was introduced here. |
| `Category.cs` / `CategoryConfiguration.cs` | BusinessId and nullable ParentCategoryId; self-referencing FK with restricted deletes. |
| `Product.cs` / `ProductConfiguration.cs` | Required BusinessId, required CategoryId and restrictive category relationship. |
| `SubscriptionItem.cs` / `SubscriptionConfiguration.cs` | ProductId, Quantity and optional relationship to Subscription; a linked subscription belongs to a Business. Create/update subscription handlers select products of that same business. |
| `Business.cs` / `BusinessConfiguration.cs` | Business aggregate, BusinessId primary key. |
| `AppDbContextModelSnapshot.cs` and the historical designer | Required uniqueidentifier category BusinessId, nullable uniqueidentifier ParentCategoryId, parent index and self-FK. No category-to-business FK in the intended model. |

The historical migration was introduced in commit `618e0b7c9514fc1389d87face03f38d4a0daaa91`. The base commit's [CI run](https://github.com/Beyenammuni/eMarket/actions/runs/53152957312) completed successfully, including the SQL Server migration lifecycle test: the ID has therefore been applied in disposable CI databases. This does **not** establish whether any deployed database has applied it. Actual Staging/Production migration history is unknown and was deliberately not queried.

## Strategy and history compatibility

A forward-only migration after this ID cannot protect data from a pending historical deletion: the original `Up` would run first. Keep the original ID, designer, Down method and final model/schema; replace only its unsafe Up path. No new migration ID is needed. EF's migration-history guards skip this ID on databases where it is already recorded. New databases and databases at the preceding schema execute the safer path. Do not remove or edit existing history rows or downgrade an already-upgraded database to force replay.

The upgraded path:

1. Requires an EF-managed transaction, with normal SQL Server XACT_ABORT behavior. Refuses a partial schema with either new column already present but the migration not recorded.
2. Takes transaction-held exclusive table locks on the ownership evidence (Businesses, Categories, Products, Subscriptions and SubscriptionItems). Schedule a maintenance window with application/background writers stopped.
3. Rejects any product pointing to a missing category, missing business or the all-zero business ID. All product rows, including inactive/soft-deleted products, contribute to ownership.
4. Rejects subscription items with missing products or linked subscriptions that are missing or owned by a different business from the product. NULL SubscriptionId is allowed by the old and current schema: preserve the detached item and use its actual product as evidence, never infer an owner from the detached item itself.
5. For every category, require exactly one distinct verified BusinessId among its products. Several products of the same business are valid; unused categories or categories shared by multiple businesses are not automatically mappable.
6. Add the two columns as nullable, then backfill by joining distinct CategoryId/BusinessId pairs. Check for incomplete backfill before making BusinessId NOT NULL; do not introduce a default owner. Add the parent index and trusted self-FK. Execute the dependent SQL through `sys.sp_executesql` after the columns exist, avoiding same-batch binding of new columns.
7. Old categories become root categories (ParentCategoryId NULL): there was no persisted hierarchy to recover in the original model. Valid post-migration hierarchies on already-applied databases are not touched. Names are not used to infer any relationships.

No Products, Categories or SubscriptionItems are deleted, recreated or re-keyed. Existing product/category and item/product/subscription FKs remain enabled and unchanged. The category-business association is validated at migration time; this patch does not add an unmodeled FK nor change application write rules.

| SQL error | Action |
|---|---|
| 51050 | Run using EF's normal transaction-enabled migration path. |
| 51051 | Stop; investigate schema/history mismatch. Do not manually mark the migration applied. |
| 51052 | Investigate invalid product category/business ownership; resolve against authoritative records. |
| 51053 | Investigate orphaned or cross-business subscription-item relationships. |
| 51054 | Investigate categories with no or multiple proven owners. |
| 51055 | Incomplete backfill; stop and investigate. |

## Operator preflight and manual remediation

The following are **read-only queries for the authorized DBA**, not executed here against Staging or Production. Run the history/schema queries first on a verified restored clone (default schema dbo). Run the legacy ownership queries only if the ID is pending and the schema is at the immediate predecessor.

```sql
SELECT MigrationId FROM dbo.__EFMigrationsHistory ORDER BY MigrationId;
SELECT COL_LENGTH(N'dbo.Categories', N'BusinessId') AS BusinessIdLength,
       COL_LENGTH(N'dbo.Categories', N'ParentCategoryId') AS ParentCategoryIdLength;

SELECT c.Id AS CategoryId, COUNT(DISTINCT p.BusinessId) AS DistinctOwners
FROM dbo.Categories AS c
LEFT JOIN dbo.Products AS p ON p.CategoryId = c.Id
GROUP BY c.Id
HAVING COUNT(DISTINCT p.BusinessId) <> 1;

SELECT p.Id AS ProductId, p.CategoryId, p.BusinessId
FROM dbo.Products AS p
LEFT JOIN dbo.Categories AS c ON c.Id = p.CategoryId
LEFT JOIN dbo.Businesses AS b ON b.Id = p.BusinessId
WHERE c.Id IS NULL OR b.Id IS NULL
   OR p.BusinessId = '00000000-0000-0000-0000-000000000000';

SELECT si.Id AS SubscriptionItemId, si.ProductId, si.SubscriptionId
FROM dbo.SubscriptionItems AS si
LEFT JOIN dbo.Products AS p ON p.Id = si.ProductId
LEFT JOIN dbo.Subscriptions AS s ON s.Id = si.SubscriptionId
WHERE p.Id IS NULL
   OR (si.SubscriptionId IS NOT NULL AND (s.Id IS NULL OR s.BusinessId <> p.BusinessId));
```

For any returned row, obtain verifiable ownership evidence from authoritative merchant/catalog records, backups and audit history. Correct existing erroneous ownership or relationships only with an approved, separately tested data-remediation plan. A category genuinely shared by businesses cannot retain both a single ID and all original product links while gaining precisely one owner; a business-approved split/mapping design is required. A category with no products may require an independently reviewed explicit mapping from CategoryId to a verified BusinessId, which this migration deliberately does not guess or bypass. Never create placeholder products or businesses, delete unmapped records, pick an arbitrary business, or disable FKs to force the upgrade.

If the migration ID is already present, the revised script will skip it. Compare catalog and subscription IDs/counts against backups or history: the original deletion, if previously performed, cannot be reversed by modifying migration code. Restore/reconcile missing records from reliable sources with authorized recovery plans. If history or data is inconsistent, stop rather than rerun the old ID.

## Deployment sequence and rollback

1. Do not deploy from an old generated SQL file. Review this change and build/test the exact desired commit. Generate a new full idempotent script with EF Core 10 (from `src/eMarket.Infrastructure`):
   ```bash
   dotnet ef migrations script --idempotent --configuration Release --project . --startup-project ../eMarket.Api --output /path/to/full-migrations-idempotent.sql
   ```
   The script is generated from the checked-out migration source, not the staging schema. Review all migrations, not just this one. Never commit credentials or expose script literals containing sensitive pre-existing test/merchant data.
2. Take and verify a restorable backup, restore to a disposable SQL Server, check actual migration history and schema, run the read-only diagnostics, and record original record IDs/counts/relationships securely. If the database is earlier than the immediate predecessor, first examine all intervening migrations; this fix cannot certify their data handling.
3. Quiesce application/background writes. Resolve every preflight error, preserve the evidence and re-test on the restored clone. Verify the full generated script separately with failure-propagating execution (e.g. SQLCMD `-b`) before approving a deployment. Retain transaction boundaries; do not continue after a SQL error.
4. Only after all review gates pass should an authorized operator consider staging deployment. Verify complete ordered migration history against the assembly, expected schema/FKs, counts and original IDs; for categories also verify all product owners match category owners and any linked subscriptions. Do not infer success from an exit code alone.
5. On failure stop. A failure during this migration rolls back its transaction, including DDL, backfill and history insertion. Earlier committed migrations will not necessarily roll back; inspect actual history and schema. Use the tested backup/restore plan if needed. The unchanged historical Down removes the two new columns (and thus post-upgrade ownership/hierarchy information); it is not an appropriate recovery method for a populated database.

## Verification coverage

`SafeCategoryBusinessMigrationTests` uses fresh, uniquely named disposable SQL Server databases and refuses a non-loopback SQL Server endpoint. It exercises EF migrations, the generated **category-only idempotent script** with exact GO boundaries/failure propagation, an already-applied history guard, and the complete EF migration chain. There are positive and negative scenarios: verified distinct businesses, multiple products of the same business, a linked subscription, an allowed detached item, original row IDs/data and counts, parent-FK validation, subsequent hierarchy preservation, shared/unmapped categories, invalid product owner, conflicting subscription and corrupt orphan item. Errors must leave the old schema, catalog records and exact history intact.

The runtime and full-script execution results are recorded below; the category-only test is not a substitute for validating the complete idempotent SQL script.

### Observed local verification

- Tooling: .NET SDK 10.0.112, EF Core CLI 10.0.2, SQL Server 2022 Developer 16.0.4315.2; SQL Server was started locally in an isolated disposable instance.
- Release build: succeeded; clean build had 99 existing compiler warnings and zero errors. Incremental rebuild of the final test changes had zero errors.
- Unit tests: 524 passed, 0 failed, 0 skipped.
- Final SQL Server run: 11 passed, 0 failed, 0 skipped (10 category migration cases and 1 existing Pazora migration lifecycle regression), in 46.7 seconds. Fresh initialization applied all 93 migrations with exact ordered history and no pending model changes. Both upgrade paths preserved all ten catalog records (3 categories, 4 products, 3 subscription items) and their relationships. Six invalid-ownership cases left data, schema and history unchanged. The injected post-backfill CREATE INDEX failure also rolled back DDL, backfill and history, preserving the pre-existing index.
- Full EF CLI `migrations script --idempotent --configuration Release --no-build`: generated successfully with 93 history insert statements, 211,276 bytes. SHA-256: `3dd37bb17254209de8ff8446cbe6ced17cd3499b8a3066e4668206ed710ef82f`.
- Script inspection: zero matches for the three legacy unconditional deletes (with or without dbo/bracket delimiters); the revised category backfill, validation and history guard are present. The generated script is a local review intermediate, not a deployable artifact.

### Blocking full-script result — do not deploy

An additional execution of the complete generated idempotent SQL file against a separate empty, disposable database on loopback SQL Server used ODBC SQLCMD `-b -I` (abort on SQL error; QUOTED_IDENTIFIER on). It **failed** with SQL Server error **207, Invalid column name 'BusinessId'** and SQLCMD exit 1. Independent database inspection found only **9 of 93** migrations applied, the last being `20260912211148_AddDeliveryAddressToOrderAndSubscription`. Categories.BusinessId did not exist, proving the repaired category migration had not been reached.

The failure is in the unchanged earlier `20260914204658_AddIyzicoMerchantFields`, which introduces Orders.BusinessId then references it through a direct raw UPDATE in the same compiled script batch. The full script is **not approved for Staging**. The category-scoped script and EF runtime migration tests exercise a different execution path and do not waive this failure. Other historical script issues may remain beyond the first failure. Resolve and verify the earlier batch issues in a separate, reviewed change; regenerate the full script and re-execute it with history/schema verification before any deployment. The earlier Iyzico migration also contains historical fixed merchant data; review it independently rather than deploying it unquestioned.

No changes to other historical migrations, production/staging application data, EF model or business logic have been made.
