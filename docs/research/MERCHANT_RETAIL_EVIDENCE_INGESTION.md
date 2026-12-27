# Merchant Retail Evidence — Ingestion Guide

## Current implementation status

The API now exposes authenticated seller write endpoints for daily closeouts, daily sales observations, availability snapshots, and unfulfilled-demand events. The caller must have the business `Products.ManageStock` permission and the seller plan must include demand forecasting.

The API currently accepts individual JSON records. A bulk CSV upload/parser is not implemented yet. Existing CSV research templates remain specifications; do not claim automated CSV import until that workflow is delivered and tested.

## Endpoint base

`/api/seller/ai/retail-evidence/{businessId}`

All requests require the existing seller JWT authorization. Use UTC ISO-8601 timestamps ending in `Z`. `BusinessDate` is the local calendar date for the branch; always supply its `TimeZoneId` when closing the day.

### 1. Record a closeout

`POST /closeouts`

```json
{
  "branchId": "00000000-0000-0000-0000-000000000001",
  "businessDate": "2026-12-26",
  "timeZoneId": "Europe/Istanbul",
  "source": "Manual",
  "idempotencyKey": "branch-1-closeout-2026-12-26-v1",
  "closedAtUtc": "2026-12-26T21:15:00Z",
  "reconciliationStatus": "Reconciled",
  "externalReference": null
}
```

The server records the authenticated user as `ClosedByUserId`; clients cannot impersonate another user. A business can have one closeout per branch/date. Re-submitting the same idempotency key and same payload returns the existing ID. Conflicting payloads are rejected.

### 2. Record a daily sales observation

`POST /sales-observations`

```json
{
  "branchId": "00000000-0000-0000-0000-000000000001",
  "productId": "00000000-0000-0000-0000-000000000002",
  "variantId": null,
  "businessDate": "2026-12-26",
  "unitsSold": 0,
  "returnedUnits": 0,
  "cancelledUnits": 0,
  "grossRevenue": 0,
  "netRevenue": 0,
  "discountAmount": 0,
  "currency": "TRY",
  "isComplete": true,
  "isExplicitZeroSales": true,
  "source": "Manual",
  "sourceRecordKey": "branch-1-product-2-2026-12-26-v1",
  "observedAtUtc": "2026-12-27T00:20:00Z",
  "closeoutId": "00000000-0000-0000-0000-000000000003"
}
```

The closeout ID must refer to a reconciled closeout for the same business, branch, and date. A complete observation must reference such a closeout. Use `isExplicitZeroSales=true` only when the source has positively confirmed zero sales for that product/variant day. Never create these rows from missing order lines.

For a product with sales, provide the actual fulfilled units, returns processed on that business date, cancellations, gross/net revenue, discount, and currency. Do not include cancelled units in `unitsSold` if the source's order export already excludes cancellations. Returns may relate to earlier sales, so `returnedUnits` can exceed same-day `unitsSold`; do not subtract returns from the demand forecast target. `netRevenue` may be negative on a refund-heavy day.

### 3. Record an availability snapshot

`POST /availability-observations`

```json
{
  "branchId": "00000000-0000-0000-0000-000000000001",
  "productId": "00000000-0000-0000-0000-000000000002",
  "variantId": null,
  "capturedAtUtc": "2026-12-26T14:00:00Z",
  "onHandUnits": 12,
  "reservedUnits": 2,
  "unavailableUnits": 1,
  "sellableUnits": 9,
  "source": "PosImport",
  "sourceRecordKey": "branch-1-product-2-2026-12-26T14:00:00Z"
}
```

The API enforces `sellableUnits = onHandUnits - reservedUnits - unavailableUnits`. Capture snapshots at a documented, consistent cadence. A single zero snapshot is a point-in-time observation, not a fully reconstructed stockout interval.

### 4. Record unfulfilled demand

`POST /unfulfilled-demand`

```json
{
  "branchId": "00000000-0000-0000-0000-000000000001",
  "productId": "00000000-0000-0000-0000-000000000002",
  "variantId": null,
  "occurredAtUtc": "2026-12-26T14:05:00Z",
  "requestedUnits": 5,
  "fulfilledUnits": 2,
  "unavailableUnits": 3,
  "reason": "OutOfStock",
  "source": "PosImport",
  "sourceEventKey": "pos-attempt-98765"
}
```

The API enforces `unavailableUnits = requestedUnits - fulfilledUnits`. These are observed unavailable units, not estimated latent demand. Record only actual customer attempts captured by the source.

## Source key requirements

- Keep keys stable across retries.
- Do not generate a new random key for each retry.
- Reusing a key with a different payload is a conflict.
- Scope keys to the merchant as implemented by unique database indexes.
- Do not overwrite historical records to correct a source error; correction/versioning is a separate pending capability.

## Product/variant mapping

- Send the actual eMarket `ProductId` and, where applicable, `VariantId`.
- The server verifies that the product belongs to the authenticated merchant and that the variant belongs to that product.
- Variant observations are stored distinctly. The current replenishment planner does not yet calculate variant-specific order quantities; do not merge variant rows into product rows.

## Real-data validation requirements

For a defensible historical validation set, provide at least 90 consecutive days for exploratory analysis and preferably 180–365 days for seasonal/robust evaluation, along with:
- complete product-day sales observations and closeouts,
- availability snapshots with known cadence,
- actual unfulfilled-demand events where captured,
- branch/product/variant mapping,
- return and cancellation definitions,
- source and timezone documentation,
- supplier order/receipt/ETA history,
- lot/expiry/waste/markdown outcomes.

Use pseudonymized, authorized merchant exports. Keep synthetic research data separate from merchant data. The current API is not a substitute for a validated POS connector or CSV bulk-import pipeline.

## 5. CSV bulk import (implemented)

The seller API now accepts the four versioned CSV templates through one bounded multipart endpoint:

`POST /api/seller/ai/retail-evidence/{businessId}/imports/{dataset}`

Supported `dataset` values:

| Dataset | Template |
|---|---|
| `closeouts` | `merchant-daily-closeouts-v1.csv` |
| `sales` | `merchant-daily-sales-observations-v1.csv` |
| `availability` | `merchant-availability-observations-v1.csv` |
| `unfulfilled-demand` | `merchant-unfulfilled-demand-v1.csv` |

Example (PowerShell):

```powershell
curl.exe -X POST "https://YOUR_API/api/seller/ai/retail-evidence/BUSINESS_GUID/imports/sales" `
  -H "Authorization: Bearer YOUR_ACCESS_TOKEN" `
  -F "file=@merchant-daily-sales-observations-v1.csv;type=text/csv"
```

The upload is limited to 10 MiB and 10,000 data rows. CSV is parsed as UTF-8 and supports quoted commas, escaped quotes, and quoted multiline fields. Header names must match the template; required columns are checked before processing. The `business_id` column is checked against the business ID in the URL. Every row then passes through the same authorized domain/application write service as the single-record endpoints.

**Import semantics are row-oriented, not all-or-nothing.** Valid rows are committed independently; invalid rows are reported with their CSV row number (up to 100 detailed errors). The response includes total, accepted, rejected, partial-import, and truncation fields. Re-uploading the same file is safe only when the source keys are stable and payloads are unchanged; a reused key with a changed payload is rejected. If the response reports rejected rows, correct the source and re-upload those rows with the original stable keys.

Import closeouts before complete sales observations. A sales row that references a closeout will be rejected unless that closeout already exists, is reconciled, and matches the same business, branch, and date. Do not treat an HTTP 200 response as proof that every row was accepted: inspect `RejectedRows` and `Errors`.

This is a first bounded CSV ingestion path, not yet a POS connector. It does not provide background jobs, resumable uploads, transactional whole-file rollback, automatic product mapping, correction/version workflows, or automated data-quality reconciliation across files. Availability snapshots still do not reconstruct stockout intervals.
