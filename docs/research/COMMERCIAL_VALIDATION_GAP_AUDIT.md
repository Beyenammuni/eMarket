# Pazora Commercial Validation — Repository Gap Audit

**Audit date:** 2026-12-27  
**Repository:** `Beyenammuni/eMarket`  
**Inspected base:** `feat/research-demand-simulation-v2`  
**Base commit:** `69a031d38c0778478d2fd4706e36e1fb25e5fa2e`  
**Purpose:** Record code-verified gaps before implementing the commercial-validation data foundation.

> This is a repository audit, not a claim of commercial validation. GitHub inspection covers committed files only; it does not establish the state of any local working tree.

## 1. Executive finding

Pazora already has meaningful retail decision-support components: merchant data-quality diagnostics, chronological observed-sales backtesting with naive baselines, advisory replenishment planning, lot-level FEFO expiry-risk estimates, a cost-backed markdown ceiling, and synthetic stockout-censoring research.

The principal blocker to a defensible commercial-accuracy claim is not the absence of another forecasting algorithm. It is the absence of an authoritative, historical, branch/product/variant-scoped observation layer that can distinguish complete zero-sales days from missing data and can reconstruct sellable availability and unfulfilled demand.

The next implementation should therefore establish the merchant evidence/data foundation and connect it to the existing planner and evaluator. It must not create a parallel forecasting or replenishment engine.

## 2. Verified existing components

| Capability | Repository evidence | Audit status |
|---|---|---|
| Merchant sales quality diagnostics | `MerchantSalesDataQualityAnalyzer`, wired through `MerchantAiAssistant`, with unit tests | Implemented; diagnostics cannot prove completeness of the source feed |
| Product-level historical sales query | `MerchantAnalyticsRepository.GetProductDailySalesAsync` | Implemented for product/day order facts; no explicit zero-day ledger or variant identity |
| Chronological demand backtesting | `MerchantDemandBacktestEvaluator`, seller report endpoint, tests | Implemented for observed sales and current baselines; source completeness remains a limitation |
| Seasonal-naive baseline | Existing evaluator and tests | Implemented |
| Advisory replenishment | `MerchantReplenishmentPlanningService` and `MerchantReplenishmentCalculator` | Implemented; only runs supplier scenarios with complete daily samples |
| Forecast calibration gate | `MerchantForecastCalibrationGate` | Implemented as an operational gate; planner currently supplies `hasCompleteDailyObservations: false`, so this does not establish a calibrated model |
| Lot expiry / FEFO risk | `MerchantExpiryWasteOpportunityBuilder` and seller endpoint | Implemented as an estimate using observed sales |
| Cost-backed markdown ceiling | Lot cost and margin-floor calculation | Implemented as a safety ceiling, not price optimization |
| Synthetic stockout censoring research | `SyntheticStockoutCensoringEvaluator` and research tooling | Implemented for synthetic data only; oracle latent demand is not deployable ground truth |
| Real merchant ingestion | `MerchantRetailEvidenceService`, four authenticated seller write endpoints, SQL tables, idempotency keys, and v1 CSV templates | Single-record JSON write path implemented; bulk CSV/POS connector, correction workflow, and end-to-end merchant ingestion validation remain incomplete |
| Real merchant validation | No authorized merchant dataset in the repository evidence | Blocked by external data |

## 3. Code-verified gaps


### 3.0 Important ownership clarification: customer decision engine vs seller retail planner

The names must not be conflated:

- `PazoraUnifiedDecisionEngine` is registered in the API and invoked by the customer unified-decision endpoint. Its current responsibility includes household basket allocation, household needs, lot/expiry review, and a simple product/branch observed-sales forecast with candidate procurement calculations.
- `MerchantReplenishmentPlanningService` is the seller-authorized retail replenishment workflow exposed through `/api/seller/ai/replenishment`. It builds product-level branch demand samples, runs the merchant backtest/calibration diagnostics, and creates purchase orders only through a separate explicit seller-confirmed endpoint.

For commercial retail validation, the seller planner and merchant analytics/data pipeline are the primary path. The customer-facing unified decision engine should only be extended where a shared, well-defined capability is genuinely reusable. Do not move seller authorization, merchant validation, or seller replenishment responsibilities into the customer endpoint, and do not create a second planner.

### 3.1 Daily closeout and observation ledger — foundation implemented; ingestion still limited

The merchant analytics repository aggregates existing order rows. It does not establish that a missing product/day row represents a confirmed zero-sales day. The data-quality analyzer correctly reports missing calendar dates as informational because it cannot distinguish zero sales from a missing source record.

Implemented on `feat/pazora-commercial-validation-foundation`: `MerchantDailyCloseout`, `MerchantDailySalesObservation`, SQL constraints/indexes, an authenticated write service, and closeout/sales-observation API endpoints. Complete observations require a reconciled closeout; explicit zero-sales observations require a complete zero-sales row and a closeout reference. Reused idempotency keys with conflicting payloads are rejected. The v1 CSV importer supports closeouts, sales, availability, and unfulfilled-demand datasets with row-level partial acceptance and explicit rejected-row reporting. SQL Server migration execution is covered by CI.

Still missing: POS connectors, audited correction/versioning, automated reconciliation against source systems, and prospective ingestion validation with an authorized merchant dataset. CSV import is a file-ingestion path, not a live POS integration.

### 3.2 Availability and unfulfilled demand — persistence implemented; interval reconstruction incomplete

Implemented on the branch: append-only branch/product/variant availability snapshots and unfulfilled-demand event records, with quantity reconciliation constraints, authenticated endpoints, and CSV ingestion. Snapshots explicitly separate on-hand, reserved, unavailable, and sellable quantities. Unfulfilled events require requested = fulfilled + unavailable. `MerchantStockoutIntervalReconstructor` groups zero-availability samples conservatively, preserves observed spans and maximum gaps, and does not bridge sparse gaps or infer latent demand. Product-level sampled stockout evidence triggers the planner's existing procurement safety gate; only explicit unavailable quantities are added to demand.

Still missing: source/POS event capture, a validated snapshot cadence, and a real-world event completeness signal. A point-in-time zero snapshot is not proof of a full-day stockout.

### 3.3 Variant-level evidence is stored; planner remains product-level

`VariantId` is persisted in sales observations, availability snapshots, unfulfilled-demand events, supplier offers, purchase-order snapshots, receipts, and inventory lots. The write service validates product/variant ownership. A separate read-only variant forecast endpoint requires complete reconciled daily observations for the full lookback window, reports a seasonal-naive backtest, and abstains when dates are missing. Variant supplier offers and variant-specific purchase orders/receipts are supported. Product-level planner paths explicitly exclude variant-level inventory, lots, offers, and POs to prevent cross-level contamination.

Still missing: an integrated variant replenishment planner, a variant-specific calibrated PO approval gate, and authorized merchant validation. Variant forecast output remains advisory and cannot create purchase orders.

### 3.4 Returns and post-sale adjustments are not reflected in demand facts

The current planner's demand query sums quantities from qualifying order items. The verified audit identifies that returns and post-sale adjustments are not deducted from historical unit demand.

**Required work:** define the demand target explicitly (gross units sold, net retained units, or customer-requested units), incorporate authoritative return/refund/adjustment facts without double counting, and report gross and net measures separately where useful.

### 3.5 Supplier inbound quantities are not time-phased

`SupplierPurchaseOrder` now snapshots an expected arrival from offer lead time, and suppliers can append ETA commitments/revisions with actor, timestamp, reason, and revision history. Immutable receipt records preserve partial receipt history and enforce order-scoped idempotency. Replenishment time-phases only accepted/partially received inbound quantities whose ETA falls within the candidate horizon. Supplier offers also require explicit offer-to-branch serviceability before discovery, planning, or PO creation.

Still missing: per-branch delivery capacity, coverage expiry/approval workflow, partial-shipment schedules, proof-of-delivery, and quality/discrepancy claims. The initial lead-time-derived expected arrival is an estimate, not a supplier promise.

### 3.6 Forecast validation is not commercial validation

The existing evaluator compares observed-sales forecasts with moving-average, last-day-naive, and seasonal-naive baselines. The current planner passes an explicit false completeness assertion to the calibration gate. This appropriately prevents incomplete order-derived observations from unlocking procurement scenarios.

The current seven-day training/evaluation defaults are useful for a transparent baseline but are not enough to establish robust seasonal, intermittent-demand, or promotion-aware performance.

**Required work:** retain the existing evaluator, strengthen it with completeness-aware observations and configurable rolling-origin windows, then evaluate only on eligible real historical observations. Report performance by product, variant, branch, demand segment, and horizon. Keep the current operational gate distinct from statistical significance.

### 3.7 FEFO and markdown outputs have explicit limits

The expiry builder evaluates product and variant lots separately. Variant lots require a complete 30-day reconciled sales window for the same branch and variant; FEFO allocation is grouped by product + variant, current variant price is used, and inactive variants are excluded. Incomplete demand history abstains. The markdown result remains a cost-backed maximum discount ceiling, not an optimized discount.

Still missing: capture of realized waste, markdowns, sell-through, and margin outcomes. Do not claim avoided waste or optimized pricing without a defensible prospective evaluation design.

## 4. External evidence required

The repository's `docs/research/REAL_MERCHANT_DATA_REQUIREMENTS.md` specifies the required pseudonymized merchant exports:

1. Daily sales including explicit zero-sales observations.
2. Timestamped sellable-availability snapshots/transitions.
3. Lot, expiry, remaining quantity, and unit-cost facts.
4. Supplier order and receipt events.
5. Failed/partially fulfilled demand events where available.

Preferred evaluation coverage is 180–365 consecutive days; 90 days is exploratory only. Data must be authorized, pseudonymized, timezone-aware, and separated from synthetic datasets.

The FreshRetailNet-50K research files in this repository are an external public benchmark, not local merchant data. They can support a separately labelled benchmark experiment, but cannot prove performance for Pazora merchants or Turkish stores.

## 5. Implementation sequence

1. **Data contracts and observation semantics:** define daily observation completeness, closeout provenance, branch/product/variant keys, and idempotency.
2. **Merchant ingestion foundation:** validate and ingest the existing CSV specifications; preserve raw provenance and reject ambiguous or conflicting records.
3. **Availability and unavailable-demand history:** persist timestamped sellable-state evidence and failed-demand events.
4. **Demand fact reconciliation:** reconcile order lines, returns, cancellations, adjustments, and explicit closeouts without double counting.
5. **Variant-aware planning:** extend the existing merchant planner and evaluator; do not create a second engine.
6. **Time-phased supplier inbound:** add expected-arrival evidence and supplier/branch coverage.
7. **Evaluation hardening:** rolling-origin real-data backtesting, segmented metrics, uncertainty calibration, and explicit abstention.
8. **Operational shadow mode:** persist immutable forecasts/recommendations and compare them with subsequent actual outcomes.
9. **Commercial pilot:** measure service, stockouts, waste, margin, and cost using a controlled or defensible matched comparison.

## 6. Acceptance and claim boundaries

- **Technically implemented:** ingestion, data semantics, planner/evaluator paths, authorization, auditability, migrations, and automated tests are verified.
- **Research-validated:** suitable real historical merchant datasets support repeatable chronological out-of-sample performance against relevant baselines, with limitations and uncertainty reported.
- **Commercially validated:** prospective real-world evaluation demonstrates repeatable forecast performance and measurable operational outcomes under a documented protocol and adequate comparison design.

Synthetic simulations, public catalog snapshots, passing CI, and the existence of APIs or dashboards do not independently satisfy the research-validated or commercially validated standards.

## 7. Initial verification evidence

- Base branch head: `69a031d38c0778478d2fd4706e36e1fb25e5fa2e`.
- Latest CI run observed for that head: [run 52150476798](https://github.com/Beyenammuni/eMarket/actions/runs/52150476798), completed successfully.
- The previous run on parent commit `092e92f89ec183bbf0e6b1dba3a12ab1de9e3e8e` failed; the subsequent commit updated the zero-sales test assertion and the latest run passed.
- These CI results verify the committed code at that head; they do not verify uncommitted local files or real-world predictive accuracy.


## 8. Implementation completed on the commercial-validation branch

Branch: `feat/pazora-commercial-validation-foundation`

The following code has been added or updated:
- Four domain evidence records: daily closeout, daily sales observation, inventory availability observation, and unfulfilled-demand event.
- EF Core configurations, DbSets, SQL Server migration `20261227150000_AddMerchantRetailEvidenceFoundation`, and model snapshot updates.
- Authorized seller write service and four API routes under `/api/seller/ai/retail-evidence/{businessId}`.
- Idempotency keys and conflict checks; product/variant ownership and branch/business authorization.
- Unit tests for domain invariants and forecast calibration gate completeness requirements.
- SQL Server migration smoke test for all four tables.
- Seller replenishment planning now prefers reconciled complete product-level observations, keeps missing dates unknown, uses gross fulfilled units as the demand target (returns remain separate), and adds only explicitly recorded out-of-stock unavailable units to planning samples; products with stockout-censored demand remain blocked from purchase-order creation.
- Data dictionary, ingestion guide, and v1 CSV templates.

### Remaining blockers after this implementation

1. CI passed for implementation commit `86ff3b88025332cf8ad3b04ee51bc835cc7909c1` in [run 52156145900](https://github.com/Beyenammuni/eMarket/actions/runs/52156145900): solution build succeeded, 383 unit tests passed, 6 SQL Server integration tests passed, and the production container built successfully. Re-run CI after any subsequent code changes.
2. Execute SQL Server integration tests for the new migration and data paths.
3. Implement bulk CSV import and a real POS integration or merchant upload workflow.
4. Implement audited corrections/versioning for closeouts and observations.
5. Complete variant-level forecasting and variant-aware supplier replenishment.
6. Reconstruct stockout intervals and validate demand recovery against actual captured demand attempts.
7. Incorporate returns, cancellations, and post-sale adjustments from authoritative transaction records into the canonical demand facts.
8. Add expected supplier arrival timestamps, partial receipt history, and supplier-to-branch serviceability.
9. Complete shadow-mode and prospective commercial validation with authorized real merchant data.

No real merchant dataset has been evaluated by this implementation. Research and commercial validation therefore remain blocked by external merchant evidence.


## 9. CSV ingestion and variant forecast implementation

- Added authenticated multipart CSV ingestion at `POST /api/seller/ai/retail-evidence/{businessId}/imports/{dataset}` for `closeouts`, `sales`, `availability`, and `unfulfilled-demand`.
- Upload limits: 10 MiB and 10,000 data rows. The endpoint validates UTF-8, required headers, business scope, and each row through the existing authorized evidence service. It returns accepted/rejected counts and bounded row-level errors. Imports are row-oriented and can partially succeed; they are not whole-file transactions.
- Added `GET /api/seller/ai/variant-demand-forecast` with branch authorization and plan-feature enforcement. It isolates each variant by `VariantId`, only accepts complete daily observations backed by reconciled closeouts, requires a full requested calendar window, and calculates a transparent seven-day seasonal-naive observed-sales baseline plus rolling backtest WAPE.
- Variant forecast results include variant-level branch inventory and explicit stockout-censoring warnings. The endpoint is read-only and always reports `CanCreatePurchaseOrders = false`; variant supplier offers and variant purchase-order execution are not supported by the current procurement model.
- Variant series with incomplete daily history are returned as withheld rather than filling missing dates with zero. Forecasts are observed-sales baselines, not latent-demand estimates.

### Verification

- CSV ingestion commit `fad1f61faad74fdf2bf6ac8250d183f458441217` passed CI in [run 52157581244](https://github.com/Beyenammuni/eMarket/actions/runs/52157581244), including build, unit/integration tests, vulnerability audit step, and production container build.
- Variant forecast implementation is on the same branch and requires its own CI completion before it is considered verified.

## 10. CI evidence for the implementation

- Verified implementation commit: `86ff3b88025332cf8ad3b04ee51bc835cc7909c1`.
- Workflow run: [52156145900](https://github.com/Beyenammuni/eMarket/actions/runs/52156145900).
- Solution build: succeeded; 0 errors (105 existing compiler warnings were reported).
- Unit tests: 383 passed.
- SQL Server integration tests: 6 passed, including the new retail-evidence migration smoke test.
- Vulnerability audit: informational step completed.
- Production container build: succeeded.

This CI evidence establishes software build/test integrity for the commit. It does not establish forecasting accuracy on real merchant data or commercial impact.


## 11. Variant forecast verification and procurement boundary (2026-12-27)

- Variant forecast commit: `a9fb59197de96811bc0bec085b7667df8cd6460a`.
- CI run: [52158363345](https://github.com/Beyenammuni/eMarket/actions/runs/52158363345) completed successfully. Build, unit/integration tests, informational vulnerability audit, and production container build all succeeded.
- The implemented endpoint remains an advisory observed-sales baseline. It does not create supplier purchase orders and does not estimate latent demand from incomplete stockout periods.
- Repository inspection confirms the procurement model is still product-scoped:
  - `ProducerSupplyOffer` identifies `ProductId`, not `VariantId`.
  - `SupplierPurchaseOrder` snapshots `ProductId`, not `VariantId`.
  - Purchase-order receipt currently creates a product-level branch inventory row and product-level inventory lot (both with null `VariantId`).
  - The producer offer uniqueness constraint is producer + product, so the current model cannot safely publish independent supplier capacity/pricing for two variants of the same product.
- Therefore, enabling variant-level purchase-order creation by merely passing a variant ID into the forecast endpoint would be unsafe: supplier capacity, price, receipt inventory, lot identity, and downstream stock accounting would remain product-level.
- Required next implementation: extend offer identity and constraints to support product-level offers and variant-specific offers without breaking existing rows; snapshot nullable `VariantId` on purchase orders; validate variant/product/offer ownership; receive into the matching variant-scoped branch inventory and lot; update variant stock consistently; preserve legacy product-only behavior; add migration, SQL Server integration tests, and idempotent receipt protection.
- Until that end-to-end work is complete, `CanCreatePurchaseOrders = false` is intentional and must remain so. No commercial or research validation claim is made.


## 12. Sampled stockout evidence reconstruction (2026-12-27)

- Added `MerchantStockoutIntervalReconstructor` to group zero-sellable availability samples by product and optional variant.
- The reconstructor preserves the observed first/last zero timestamps, sample count, observed span, maximum gap, and a nearby positive-availability recovery observation when present.
- It does not claim continuous stockout between samples, extrapolate across gaps larger than the configured maximum, or infer latent demand.
- Added unit tests for recovery observations, sparse gaps, product/variant isolation, duplicate timestamps, and invalid/future timestamps.
- Integrated product-level sampled stockout evidence into `MerchantReplenishmentPlanningService`: any sampled product-level stockout now places the product behind the existing forecast/PO safety gate, even if no unfulfilled-demand event was captured. Explicitly recorded unavailable units remain the only lost-demand quantities added to demand samples.
- This is a conservative safety gate and evidence grouping, not a completed demand-recovery model. Variant samples remain isolated and are not promoted into product-level demand.
- CI must pass for the current PR head before this integration is considered verified. Real merchant validation remains outstanding.


## 13. Variant-aware supplier procurement foundation (2026-12-27)

- Added nullable `VariantId` to producer supply offers and supplier purchase-order snapshots. Existing product-only rows remain valid and keep `VariantId = null`.
- Producer offers now have a unique identity per producer + product + optional variant, with a composite product/variant foreign key to prevent cross-product variant assignment.
- Seller offer creation validates that an optional variant is active and belongs to the selected producer product; variant offers use the variant's configured price and retain the product currency.
- B2B purchase-order creation snapshots the selected offer's variant. Receiving writes stock to the matching branch/product/variant inventory row and creates the matching variant-scoped inventory lot.
- Product-level seller replenishment and customer decision workflows explicitly exclude variant offers, variant purchase orders, variant lots, and variant inventory from product-level calculations. This prevents variant quantities from inflating a product-level demand or stock position.
- Added migration `20261227170000_AddVariantAwareSupplierProcurement`, model snapshot updates, and unit tests for variant identity while preserving legacy product-only orders. SQL Server integration coverage now includes variant offer, lot, inventory, and inbound-order rows to verify product-level planner isolation.
- Variant forecast endpoint remains read-only and `CanCreatePurchaseOrders = false`: no automated variant forecast-to-PO planner, variant-specific forecast calibration gate, supplier ETA/serviceability, or receipt idempotency workflow is claimed complete.
- Variant procurement CI run 52163991659 also covers the branch head containing this milestone; the separate receipt-idempotency follow-up is recorded in section 14.


## 14. Supplier receipt idempotency and immutable partial-receipt history (2026-12-27)

- Added immutable `SupplierPurchaseOrderReceipt` records linked to the purchase order and the exact inventory lot created by that receipt.
- Receipt creation now requires an `Idempotency-Key` HTTP header (1–120 characters), scoped to the purchase order.
- Replaying the same key with the same quantity, lot code, expiry date, and storage condition returns the current purchase-order response without changing supplier capacity, received quantities, branch inventory, or lot balances. The response includes `Idempotent-Replay: true`.
- Reusing a key with a different receipt payload is rejected with HTTP 409.
- Added a unique SQL index on purchase order + idempotency key, a unique receipt-to-lot index, immutable receipt history retrieval, EF configuration, model snapshot, and migration `20261227190000_AddSupplierPurchaseOrderReceiptIdempotency`.
- The authorized receipt-history route is `GET /api/b2b/purchase-orders/{purchaseOrderId}/receipts?businessId={businessId}`; it is available to an authorized buyer or supplier business.
- Unit tests cover payload equality and validation. SQL Server integration coverage verifies persistence and database-level duplicate-key rejection, plus migration rollback/re-apply.
- CI run [52163991659](https://github.com/Beyenammuni/eMarket/actions/runs/52163991659) passed: build, 393 unit tests, 6 SQL Server integration tests (including migration snapshot comparison, receipt persistence, and duplicate-key rejection), informational vulnerability audit, and production container build.
- Partial shipment scheduling, supplier serviceability, discrepancy/quality claims, and supplier-specific SLA calibration remain separate work. ETA history and descriptive reliability metrics are implemented in section 15.


## 15. Supplier ETA commitments and observed delivery reliability (2026-12-27)

- New purchase orders snapshot `ExpectedArrivalAtUtc` from the supplier offer's `LeadTimeDays`. The migration backfills existing orders from their linked offer lead time and creation timestamp; this is a historical estimate, not proof of a supplier promise.
- Suppliers can publish or revise a committed ETA only after accepting an order or while it is partially received. The first commitment must be recorded before any receipt; later revisions may be recorded during partial receipt. Each change is append-only, recording previous/new ETA, revision number, user, timestamp, and optional reason.
- Buyer and supplier businesses can read the authorized ETA revision history. The current commitment is also returned with purchase-order details.
- Merchant replenishment now counts only accepted or partially received inbound quantities whose expected or supplier-committed ETA is in the future and falls within the candidate offer's lead-time horizon. Submitted, overdue, and out-of-horizon units are excluded from that scenario's inventory position.
- Unified procurement applies the same future-ETA and planning-horizon boundary. An unconfirmed ETA uses the original supplier offer lead-time estimate and is not presented as a supplier-confirmed promise.
- Added a Pro-gated supplier reliability endpoint. It evaluates fully received purchase orders against the first supplier ETA commitment (revision 1), reports ETA coverage, on-time completion rate, average completion delta and lateness, and marks fewer than three observations as `InsufficientHistory`. It is descriptive evidence, not a trained score or guaranteed service-level claim.
- Migration `20261227210000_AddSupplierPurchaseOrderEtaTracking`, EF configuration/model snapshot, domain and API endpoints, unit tests, and SQL Server migration/history persistence coverage have been added.
- This ETA milestone is awaiting its own full CI run. Supplier service-area coverage, delivery capacity by branch, partial-shipment schedules, quality/discrepancy claims, and contractual SLA calibration remain outstanding.


## 16. Explicit supplier branch serviceability (2026-12-27)

- Added `ProducerSupplyOfferBranchCoverage`, an explicit offer-to-destination-branch relationship. The supplier must declare a branch serviceable; the system does not infer delivery coverage from `IsLocal`, city names, or distance.
- Suppliers can activate/deactivate coverage through `PUT /api/seller/producers/offers/{offerId}/branch-coverage`. The route verifies supplier ownership, active destination branch, and approved active buyer business.
- The seller's offer list returns `ServiceableBranchIds` so the supplier can audit configured destinations.
- Direct B2B purchase-order creation now rejects offers without active coverage for the requested destination branch.
- Merchant replenishment queries only offers explicitly covering the selected branch and revalidates coverage again inside the purchase-order transaction.
- Unified decision procurement carries serviceable branch IDs into the deterministic engine and allocates an offer only to branches covered by that offer.
- Added migration `20261227220000_AddProducerOfferBranchCoverage`, EF configuration/model snapshot, domain lifecycle tests, unified-engine branch-isolation tests, and SQL Server replenishment integration fixture coverage.
- CI run [52168020949](https://github.com/Beyenammuni/eMarket/actions/runs/52168020949) passed: build, 401 unit tests, 6 SQL Server integration tests (including migration rollback/re-apply, branch coverage persistence/uniqueness, and branch-aware replenishment), informational vulnerability audit, and production container build.
- Per-branch delivery capacity, coverage expiry/approval workflow, partial shipment schedules, and proof-of-delivery remain outstanding.


## 17. Variant-scoped expiry and markdown guardrails (2026-12-27)

- The expiry-waste endpoint now analyzes variant lots independently instead of excluding every variant lot or mixing variants under the product's sales rate.
- Variant demand is used only when all 30 calendar days are represented by complete daily sales observations whose closeouts are reconciled and match the same business, branch, and business date. Missing days are not filled with zero; incomplete windows abstain.
- FEFO depletion is grouped by product + variant, so sales for one size/pack/variant cannot consume another variant's lot exposure.
- Variant current price is used with the product currency and the lot's recorded unit cost. The output includes the variant ID and variant name in the lot label.
- Inactive variants are not eligible for sale or markdown. A complete 30-day window with zero sales is reported as `ZeroObservedDemand`; an incomplete window is `DemandHistoryInsufficient`.
- Base product lots for products that have variants remain excluded because no reliable product-level demand mapping is established for those lots. Variant lots without a matching variant record are also excluded and counted.
- The existing markdown output remains a cost-backed maximum discount ceiling that preserves a configured gross-margin floor. It is not price elasticity, optimized discount selection, or measured waste reduction.
- Added variant-specific FEFO/markdown unit tests and complete-closeout query logic.
- CI run [52169282017](https://github.com/Beyenammuni/eMarket/actions/runs/52169282017) passed: build, 403 unit tests, 6 SQL Server integration tests, informational vulnerability audit, and production container build.
