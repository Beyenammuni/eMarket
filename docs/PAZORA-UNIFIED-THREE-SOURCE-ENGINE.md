# Pazora Unified Three-Source Decision Engine

## Status

This increment adds a deterministic application-layer decision engine and unit tests. It is an executable decision-support core, not yet a production-connected workflow. Existing BranchInventory remains aggregate stock; the engine consumes explicit lot snapshots and verified producer offers supplied by an integration layer.

## Three connected inputs

1. Household: budget, currency, planning window, required products/quantities and priority.
2. Retail inventory: branch/product/lot quantities, unit prices, expiry date, storage verification and safety status.
3. Demand and local supply: daily observed sales by product/branch and verified producer offers with capacity, price and lead time.

## Decisions produced

- Household basket allocations by lot, respecting budget and FEFO ordering.
- Unfulfilled household quantities.
- Near-expiry lot review candidates; no automatic markdown, donation or stock mutation.
- A seven-calendar-day moving-average demand baseline for a configurable retail horizon.
- Replenishment allocations against verified producer capacity and lead times, with optional local-producer preference.
- Explicit warnings for unknown safety status, unverified storage, expired lots, missing demand and uncovered replenishment.

## Safety and modeling boundaries

- Only lots explicitly marked VerifiedSafe, with verified storage conditions, positive available quantity, matching currency and sufficient remaining shelf life can enter the household basket.
- Expired, unknown-safety and storage-unverified lots are excluded.
- FEFO is deterministic; lot expiry is not itself proof of food safety.
- Forecast accuracy is not measured. Seven-day history is a simple baseline, not a trained predictive model or seasonal forecast.
- Producer offers are recommendations only. The engine does not create purchase orders or claim supplier integration exists.
- Household basket budget and merchant procurement budget are separate constraints.
- No automatic discounts, donations, order creation, inventory mutation or household-to-household matching are performed.
- The existing aggregate inventory model has no lot-level expiry fields. Historical stock must not be assigned fabricated lot dates.

## Remaining production integration gates

1. Add a persisted InventoryLot aggregate, EF configuration and migration with reconciliation to BranchInventory; leave legacy stock explicitly unallocated.
2. Integrate lot receipt, blocking, reservation and FEFO fulfillment transactionally into existing order workflows.
3. Add a verified local-producer/supplier domain and seller-managed capacity, price, availability and lead-time records.
4. Connect customer household needs/profile with explicit consent and privacy boundaries; do not infer household quantities from health data.
5. Build product/branch historical demand snapshots and backtesting before describing the forecast as accurate.
6. Expose scoped customer and seller APIs, frontend workflows, audit trail and event-triggered incremental replanning.
7. Validate the full path with database integration tests and production CI.

This increment is intentionally the shared decision core that later integrations can call; it does not pretend that missing persisted lot or supplier systems already exist.
