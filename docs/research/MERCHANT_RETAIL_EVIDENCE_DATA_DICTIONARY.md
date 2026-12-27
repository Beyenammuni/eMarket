# Merchant Retail Evidence — Data Dictionary

**Status:** Implemented persistence and authenticated write API; ingestion is append-only.  
**Scope:** Merchant, branch, product, and optional variant observations.  
**All timestamps:** UTC unless explicitly named as a business date.

## Core rules

1. A missing row is unknown. It is never a zero-sales observation.
2. A complete daily sales observation must reference a reconciled daily closeout for the same business, branch, and business date.
3. An explicit zero-sales observation must be complete and contain zero units, returns, cancellations, gross revenue, net revenue, and discounts.
4. Product-level and variant-level observations are stored separately. The planner must not silently roll variants into product totals.
5. Availability snapshots are immutable observations, not proof of continuous availability between snapshots.
6. Unfulfilled-demand events are direct observations of attempted demand. They are not estimated latent demand.
7. Every external record requires a stable source key. Reusing a key with a different payload is a conflict.

## Tables

### MerchantDailyCloseouts

| Field | Meaning |
|---|---|
| Id | Internal closeout ID |
| BusinessId / BranchId | Owning merchant and branch |
| BusinessDate | Local business calendar date |
| TimeZoneId | IANA or supported .NET time-zone identifier used by the branch |
| Source | Manual, POS, CSV, or integration source label |
| IdempotencyKey | Stable unique key for the closeout request within the business |
| ClosedByUserId | Authenticated user who submitted the closeout, when manual |
| ClosedAtUtc | UTC submission time |
| ReconciliationStatus | Reconciled, Pending, or Exception |
| ExternalReference | Optional POS/import batch reference |

A closeout asserts that the branch day has been reviewed. It does not create per-product zero rows automatically. The seller or source must submit an explicit product/variant observation for each product-day whose zero-sales status is known.

### MerchantDailySalesObservations

| Field | Meaning |
|---|---|
| BusinessId / BranchId / ProductId / VariantId | Observation scope |
| BusinessDate | Local business date, not a UTC date |
| UnitsSold | Gross fulfilled units recorded as sales |
| ReturnedUnits | Units returned on this business date; may exceed UnitsSold because the return can relate to an earlier sale |
| CancelledUnits | Cancelled units reported separately; they are not subtracted again from UnitsSold |
| GrossRevenue | Revenue before discounts/returns according to the source's documented convention |
| NetRevenue | Net revenue after discounts/refunds; may be negative on refund-heavy days and cannot exceed GrossRevenue |
| DiscountAmount | Recorded discount amount |
| Currency | ISO-style three-letter currency code |
| IsComplete | Whether this product/variant day is complete and reconciled |
| IsExplicitZeroSales | True only for a complete all-zero observation |
| Source / SourceRecordKey | Provenance and idempotency |
| ObservedAtUtc | UTC ingestion/observation timestamp |
| CloseoutId | Required for complete observations |

`NetUnitMovement = UnitsSold - ReturnedUnits` is a same-day stock-flow indicator only; it is not the demand target because returns can relate to earlier sales. Demand forecasting uses gross fulfilled `UnitsSold`. Gross units, returned units, cancellations, gross/net revenue, and discounts remain separately available for reconciliation.

### MerchantInventoryAvailabilityObservations

| Field | Meaning |
|---|---|
| BusinessId / BranchId / ProductId / VariantId | Observation scope |
| CapturedAtUtc | UTC snapshot time |
| OnHandUnits | Physical units represented by this snapshot |
| ReservedUnits | Units reserved and unavailable for new demand |
| UnavailableUnits | On-hand units blocked, damaged, expired, or otherwise not sellable |
| SellableUnits | Must equal OnHandUnits - ReservedUnits - UnavailableUnits |
| Source / SourceRecordKey | Provenance and idempotency |

A snapshot with SellableUnits = 0 is a point-in-time stockout observation. It does not establish the exact beginning/end of a stockout interval without subsequent observations.

### MerchantUnfulfilledDemandEvents

| Field | Meaning |
|---|---|
| BusinessId / BranchId / ProductId / VariantId | Observation scope |
| OccurredAtUtc | UTC time of attempted demand |
| RequestedUnits | Total units requested |
| FulfilledUnits | Units fulfilled |
| UnavailableUnits | Must equal RequestedUnits - FulfilledUnits |
| Reason | Source-provided reason, e.g. OutOfStock |
| Source / SourceEventKey | Provenance and idempotency |

These events represent explicitly recorded attempts. Absence of events does not imply absence of lost demand.

## Current limitations

- There is not yet a CSV file-upload/bulk-import endpoint; the write API accepts one record per request.
- Daily closeout corrections/versioning are not yet implemented. A second closeout for the same branch/date is rejected; do not edit database rows directly.
- Variant-level evidence is stored, but the replenishment planner currently uses only product-level observations and explicitly warns when variant data is present.
- Inventory snapshots do not yet reconstruct stockout intervals or guarantee observation cadence.
- These tables do not themselves prove commercial forecast accuracy.
