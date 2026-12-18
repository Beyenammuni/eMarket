# Pazora — Lot/Expiry Tracking and Household Matching Design

**Status:** design gate for the next implementation phase. This document does not claim that lot-level expiry tracking, household matching, or waste measurement is implemented.

## 1. Findings from the current model

The current inventory aggregate is `BranchInventory`, keyed by branch, product, and optional variant. It stores physical quantity and reserved quantity. It has no lot identifier, receipt date, expiry date, or storage-condition history.

The order model records product/variant and quantity, but does not record which physical lot fulfilled an order. Therefore the current sales history cannot be used to infer which batch was sold or whether a near-expiry batch was saved from disposal.

Customer addresses already support optional latitude/longitude, but coordinates can be absent. There is no dedicated, explicit consent record for receiving nearby surplus offers. Address presence must not be treated as marketing or location-sharing consent.

## 2. Lot data model to implement

Add a separate `InventoryLot` aggregate/entity rather than adding one expiry date to `BranchInventory`. A single product/variant can arrive in multiple lots with different expiry dates.

Required fields:

- `Id` (Guid)
- `BranchId`, `ProductId`, optional `VariantId`
- `LotCode` (merchant-entered, optional where supplier does not provide one)
- `ReceivedAtUtc`
- `ExpiryDate` (date-only; nullable only for products that legally/operationally have no expiry date)
- `QuantityReceived`, `QuantityRemaining`, `ReservedQuantity`
- `StorageCondition` / handling note and `StorageVerifiedAtUtc`
- `CreatedAtUtc`, `UpdatedAtUtc`, row-version/concurrency token

Constraints and invariants:

1. Quantities are non-negative and `ReservedQuantity <= QuantityRemaining <= QuantityReceived`.
2. The lot's branch/product/variant combination must exist and the variant must belong to the product.
3. Sum of lot remaining quantities must never exceed the corresponding branch inventory's physical quantity.
4. Untracked legacy stock remains explicitly unallocated; do not fabricate lot dates for historical inventory.
5. Lot quantities must be reconciled with aggregate branch stock in one serializable transaction.
6. Sales reservations and fulfillment must allocate from eligible lots using FEFO (earliest expiry first), while preserving the existing aggregate stock invariant.
7. A lot that is expired, recalled, blocked, or has unverified required storage conditions is not eligible for offers or fulfillment.
8. Expiry is not proof of safety: business staff remain responsible for product-specific handling and applicable food-safety rules.

Suggested migration rollout: create the lot table empty; do not backfill synthetic lots from aggregate stock. Existing inventory remains untracked until merchants record real receipts/lots. Add an explicit migration/report for unallocated legacy quantity rather than silently treating it as expiry-aware.

## 3. API contract (seller)

Proposed endpoints, all authenticated and scoped to a business/active branch:

- `GET /api/seller/inventory/lots?businessId=...&branchId=...`
- `POST /api/seller/inventory/lots` — record a real received lot.
- `PATCH /api/seller/inventory/lots/{lotId}` — correct metadata only; quantity adjustments must be audited.
- `POST /api/seller/inventory/lots/{lotId}/block` — block a lot from sale/offer pending inspection.

Every write must authorize `Permissions.Business.View` plus a dedicated inventory-management permission where available. Never accept a business or branch scope without validating ownership and active status. Log actor, timestamp, reason, old/new quantity, and lot identifiers for corrections.

The surplus response should become expiry-aware only when it can prove that the displayed excess is backed by eligible, lot-tracked units. Mixed tracked/untracked stock must be shown separately. Do not silently infer expiry for untracked stock.

## 4. Household matching — opt-in and recommendation-only first

The current `UserAddress` coordinates are optional and do not constitute consent. Add a separate preference/consent record before matching:

- explicit opt-in for nearby surplus notifications/offers;
- selected service radius or delivery area;
- selected product categories and notification frequency;
- consent timestamp, policy/version, revocation timestamp;
- optional dietary preferences only when separately and explicitly provided for this feature.

Do not read or reuse health-profile/allergy data for surplus targeting by default. Such data is sensitive; a future use requires a separate explicit purpose, access control, retention policy, and user-facing explanation.

Matching flow:

1. Seller publishes/reviews a specific offer linked to a branch and one or more eligible lots.
2. Server checks lot quantity, expiry window, storage verification, branch delivery/pickup coverage, and offer status.
3. Server matches only opted-in households. Distance is calculated server-side; never expose household coordinates to merchants or other customers.
4. The first release produces private recommendations/notifications only. No automatic cart insertion, reservation, donation, discount, or order creation.
5. When a household chooses an offer, re-check lot availability and expiry transactionally before reservation.
6. Consent revocation immediately excludes the household from future matching.

For missing coordinates, use a user-selected district/service area rather than estimating a precise location. Do not expose a household list to sellers; sellers see aggregate reach/engagement only.

## 5. Waste and savings measurement

Record auditable events tied to offer and lot:

- quantity made eligible for offer;
- quantity viewed/reserved/purchased;
- quantity sold before expiry;
- quantity remaining at expiry;
- quantity donated (with recipient confirmation);
- quantity returned or disposed, with reason and timestamp;
- markdown amount and actual customer savings.

Report **verified sold-before-expiry quantity** separately from **estimated avoided waste**. Avoided waste requires a defensible counterfactual and should not equal every discounted unit. Publish methodology, baseline window, and confidence/limitations with every pilot report.

## 6. Acceptance tests before consumer rollout

- Lot totals cannot exceed branch stock; concurrent updates cannot oversell.
- FEFO allocation is deterministic and never allocates expired/blocked lots.
- Branch/business authorization is tested for every read and write.
- No lot expiry means no expiry-based consumer claim.
- Untracked legacy stock never appears as expiry-confirmed surplus.
- Consent is required, revocable, versioned, and enforced server-side.
- Matching does not expose exact household coordinates or sensitive profile fields.
- Offer acceptance revalidates lot stock and expiry within a transaction.
- Waste metrics reconcile to lot/order/return/disposal events and clearly separate measured from estimated outcomes.

## 7. Implementation order

1. Implement lot entity, EF configuration, migration, and domain tests.
2. Add seller lot receipt/list/block workflows and reconciliation with `BranchInventory`.
3. Integrate FEFO reservation/fulfillment into existing order stock services; add concurrency/integration tests.
4. Add explicit household consent/preferences and privacy review.
5. Add recommendation-only matching and opt-out tests.
6. Add offer reservation/purchase flow.
7. Add event-based waste measurement and a controlled store pilot.

Until steps 1–3 are complete, the current surplus engine remains a historical-sales review signal, not expiry detection. Until steps 4–6 are complete, no household matching should be enabled.
