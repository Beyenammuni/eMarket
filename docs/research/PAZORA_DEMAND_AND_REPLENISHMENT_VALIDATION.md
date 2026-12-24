# Pazora Demand and Replenishment Validation

**Status date:** 2026-12-24  
**Repository:** `Beyenammuni/eMarket`  
**Purpose:** Separate implemented capabilities, reproducible synthetic experiments, and evidence that still requires authorized merchant data.

## 1. Evidence boundary

The Batman Sanal Market public catalog is an observed product/variant snapshot. It is not a sales ledger or historical inventory export. The V1 and V2 research datasets generated from it are synthetic. V2's latent demand, inventory, replenishment, realized sales, lost sales, prices/promotions, trend, and seasonality are model assumptions. They must not be described as retailer observations or used as proof of real-world forecast accuracy.

The V2 generator deliberately does not reinterpret the catalog's point-in-time availability as historical stock. This is correct and must remain true.

## 2. Existing production capabilities on main

### Product demand forecast

- `MerchantDemandForecaster.BuildProducts` provides a transparent seven-day moving-average baseline at product level.
- Forecast records are explicitly marked `AccuracyMeasured = false` until a backtest is run.
- The forecast is not a trained seasonal model and cannot infer demand for products with no sales rows in the selected period.

### Chronological backtest

- `MerchantDemandBacktestEvaluator` performs rolling chronological evaluation. Training windows precede their forecast windows; it does not randomly shuffle dates.
- Current default: 7 training days, 7 forecast days, 7-day step.
- Metrics include MAE and WAPE for the moving-average forecast and a last-observed-day naive baseline. **MAE is currently calculated on each full evaluation-window total (for the default, a 7-day total), not as a daily one-step MAE**; preserve this definition when interpreting or comparing reported values.
- **Seasonal-naive comparison must be evaluated at daily granularity.** With the current 7-day forecast horizon, summing seven same-weekday-last-week forecasts produces exactly the same 7-day total as the 7-day moving-average forecast. Adding that comparator only to the current window-total metrics would therefore be redundant and could misleadingly appear to add an independent benchmark. Before adding it, expose per-day actuals/forecasts and calculate daily MAE/WAPE (or use a horizon that makes the aggregate forecasts non-equivalent); compare all models on identical dates and products.
- Zero actual demand yields a null WAPE, not division by zero.
- The seller endpoint already exists: `GET /api/seller/ai/demand-backtest`.
- The endpoint requires authentication, `Permissions.Business.View`, and the PRO `MerchantAssistant` feature. It accepts a business, optional branch, and UTC date range of 14–366 days. The default range is 90 days.
- Sales facts are read from Paid, Processing, Shipped, and Delivered orders, grouped by product and order-created calendar day. Missing product/day rows are treated as zero.

### Replenishment

- Seller planning endpoint: `GET /api/seller/ai/replenishment`.
- It uses 14–90 days of daily sales observations, branch-eligible stock, outstanding accepted/partially received inbound purchase orders, and verified supplier offers.
- The calculator uses average daily demand, sample standard deviation, a normal-approximation z-score for the selected service-level target, supplier lead time, declared MOQ/order multiples, and supplier capacity.
- Recommendations remain advisory. They do not create purchase orders or mutate stock/capacity.
- A target service level is not a measured achieved service level. The normal approximation is not calibrated for intermittent demand.

## 3. Reproducible sensitivity examples (synthetic fixtures only)

The following calculations exercise the existing `MerchantReplenishmentCalculator`. They are deliberately illustrative and are not Batman Sanal Market or any merchant's sales results.

### A. Lead-time sensitivity with constant demand

Fixture: 28 days at exactly 4 units/day; service level 95%; eligible on-hand 8; accepted inbound 8; inventory position 16; supplier capacity 9; MOQ 12; order multiple 5.

Constant demand has zero sample standard deviation, so safety stock is zero in this fixture.

| Supplier lead time | Lead-time demand / reorder point | Raw shortage | Rounded suggestion | Capacity shortfall |
|---:|---:|---:|---:|---:|
| 3 days | 12 | 0 | 0 | 0 |
| 5 days | 20 | 4 | 15 | 6 |
| 7 days | 28 | 12 | 15 | 6 |

Interpretation: longer lead time increases the reorder point. MOQ and pack-size rounding make the order suggestion discrete, so different shortages can produce the same rounded suggestion. Supplier capacity remains a separate constraint.

### B. Service-level sensitivity with intermittent synthetic demand

Fixture: 28 alternating daily observations of 0 and 8 units (mean 4; sample standard deviation approximately 4.073); lead time 5 days; inventory position 16; MOQ 12; order multiple 5; supplier capacity 9.

| Target service level | Safety stock | Reorder point | Rounded suggestion | Capacity shortfall |
|---:|---:|---:|---:|---:|
| 90% | 12 | 32 | 20 | 11 |
| 95% | 15 | 35 | 20 | 11 |
| 97% | 18 | 38 | 25 | 16 |
| 99% | 22 | 42 | 30 | 21 |

Interpretation: higher target service levels increase the normal-approximation safety stock and reorder point. The alternating 0/8 fixture is intentionally intermittent; a normal approximation may be statistically weak for such demand. This table tests deterministic calculator sensitivity, not the validity of the distributional assumption.

### C. Demand-level sensitivity

Using the same 28-day alternating pattern, but scaling the nonzero day to 8, 10, and 12 units, with a 5-day lead time and a 95% target service level:

| Synthetic daily pattern | Mean daily demand | Approx. daily sample SD | Reorder point |
|---|---:|---:|---:|
| 0 / 8 | 4 | 4.073 | 35 |
| 0 / 10 | 5 | 5.092 | 44 |
| 0 / 12 | 6 | 6.110 | 53 |

Interpretation: the calculator responds to both the level and variability of demand. These are controlled input perturbations, not fitted demand scenarios.

## 4. How to run the real-data backtest

Use an authorized seller account with the required PRO feature and a business/branch containing complete historical order records. Prefer at least 180 days when available; the endpoint permits 14–366 complete UTC days.

Example PowerShell (replace placeholders; do not commit or share access tokens):

```powershell
$headers = @{ Authorization = "Bearer $accessToken" }
$uri = "$apiBase/api/seller/ai/demand-backtest?businessId=$businessId&fromUtc=2026-06-01T00:00:00Z&toUtc=2026-12-01T00:00:00Z"
Invoke-RestMethod -Method Get -Uri $uri -Headers $headers
```

Add `&branchId=<branch-guid>` for a branch-specific evaluation. The end date is exclusive and must be a UTC midnight not later than the current UTC day. Do not paste bearer tokens into issues, reports, or chat.

Record the exact business/branch scope, UTC range, evaluation-window count, product count, MAE, WAPE, naive-baseline WAPE, and data limitations. Preserve the raw response with access-controlled storage and redact customer-identifying fields before research use.

## 5. Remaining work and acceptance criteria

1. **Run on actual sales:** obtain authorized transaction history with product ID, order-created date, and quantity. Verify date coverage, duplicates, returns/cancellations, and ingestion completeness. The public catalog cannot supply this.
2. **Baselines implemented:** the seasonal-naive comparator (same weekday from the final complete training week) and daily MAE/WAPE for moving-average, last-day naive, and seasonal-naive forecasts are implemented in `MerchantDemandBacktestEvaluator`. PR #45 was merged and its CI run 51346114303 passed. Compare all models on identical rolling product-day windows. This is implementation verification, not proof that any model is more accurate on merchant data.
3. **Interpret stockouts:** acquire historical on-hand/availability and inbound receipt history. Sales-only data are censored when stock is unavailable; zero sales must not automatically be interpreted as zero latent demand.
4. **Validate replenishment:** evaluate stockout rate, fill rate/service level, excess inventory, and capacity shortfall on a chronological holdout or replay using actual historical inventory and receipts. A requested service-level percentage is not evidence that the achieved service level met that target.
5. **Publish the experiment report:** document dataset provenance, data cleaning, train/test windows, baseline definitions, metrics, scenario assumptions, confidence/uncertainty, and limitations. Separate observed, derived, and simulated values in every table.

## 6. Current conclusion

The software now contains a product-level moving-average forecast, chronological backtesting with daily and window-total moving-average/last-day/seasonal-naive metrics, a seller backtest API, and an advisory lead-time replenishment calculator. The separate `Pazora.ResearchCatalog` tool also contains a synthetic periodic-review policy replay and scenario comparison for no-replenishment, fixed-quantity, and order-up-to policies (PR #47, merged 2026-12-24; PR-head CI passed). These synthetic replays verify deterministic policy behavior and sensitivity only. **Actual merchant forecast accuracy, achieved service level, historical replenishment performance, and real-world waste/cost benefit remain unmeasured until authorized historical sales, inventory, and receipt data are evaluated.**


## 7. Synthetic replenishment policy replay (implemented; not merchant evidence)

PR #47 was merged into `main` on 2026-12-24 (merge commit `879e99df79b20df286ad673474e922b4be335ab2`). The research-only `Pazora.ResearchCatalog` tool can replay a fixed-forecast periodic-review policy against explicitly synthetic V2 latent demand and compare no-replenishment, fixed-order-quantity, and order-up-to scenarios on the same dataset.

The replay reports fill rate, lost sales, stockout days, average/ending inventory, orders, units ordered, supplier-capacity shortfall, holding cost, and outstanding pipeline. It rejects non-synthetic inputs and missing product-days. The policy does not read future latent demand to make order decisions.

PR-head CI run 51361438568 passed build, tests (including SQL Server migration and lot-lifecycle integration), informational vulnerability audit, and production container build. The post-merge CI run was still queued at the time of this document update.

Important limitations: the replay is not connected to actual merchant transactions and is not the production planner. It does not yet model MOQ/order multiples, fixed ordering costs, stochastic delivery delays, perishable inventory/expiry, returns, substitutions, or multi-echelon supply. No commercial or scientific superiority claim can be made from these synthetic scenarios.


## 8. Uncertainty and stockout-censoring diagnostics

### Observed-sales prediction interval

The chronological backtest now computes an expanding-window empirical central 80% interval for daily observed sales. For each forecast window, the lower and upper residual offsets are the empirical 10th and 90th percentiles of completed earlier out-of-sample daily residuals for that product. At least seven prior residuals are required. Current-window actuals are added to the calibration pool only after the entire window has been evaluated, and prior-window residual dates at or after the current forecast origin are excluded.

The report includes the number of product-day interval evaluations, realized coverage, and average interval width. Coverage is measured, not assumed to be 80%. This is an empirical diagnostic rather than a formal coverage guarantee; small calibration samples, nonstationarity, and serial dependence can reduce reliability.

Crucially, this interval describes **realized sales**, not latent demand. When stock is unavailable, realized sales are censored and this interval does not recover the unobserved units.

### Synthetic stockout-censoring experiment

`SyntheticStockoutCensoringEvaluator` operates only on V2 synthetic datasets where latent demand and lost sales are known by construction. It reports:
- Product-days with positive simulated lost sales.
- Latent demand, realized sales, and lost-sales units.
- Lost sales as a share of latent demand.
- Chronological forecast error when training on realized sales but scoring against future latent demand.
- A latent-demand-history oracle comparator, explicitly marked as non-deployable.

A deterministic unit-test fixture verifies the arithmetic: 7 of 21 product-days are censored, 33 of 105 latent-demand units are lost, and the realized-sales-trained moving average has 47.14% WAPE against latent demand while the latent-demand oracle has 0% WAPE on that fixture. These values validate the test fixture only; they are not a general simulation result or merchant evidence.

### Real merchant stockout evaluation — still blocked by source data

The current production sales repository has no historical product/branch availability timeline or persisted failed-demand attempts. Current `BranchInventory.UpdatedAt` is only the last update timestamp and cannot reconstruct past stock levels. Current inventory lots and order-lot allocations do not provide a complete daily history of sellable availability. Therefore the production endpoint continues to return `stockoutCensoringEvaluated = false`, and zero realized sales must not be interpreted as zero demand.

To enable real evaluation, the next production-data capability must capture append-only branch/product sellable-availability transitions (including lot eligibility, storage verification, expiry, receipts, sales, cancellations, and stock adjustments) and, where legally/operationally appropriate, quantities requested but unavailable at checkout. Historical data before capture begins cannot be reconstructed unless the merchant can supply archived inventory/receipt exports.

Acceptance criteria for real evaluation:
1. Validate branch/product/variant scope and business isolation.
2. Reconstruct sellable availability through time, not only current stock.
3. Mark product-days with any unavailable interval as censored; preserve the distinction between observed sales and unknown lost demand.
4. Exclude or explicitly model censored observations during training and evaluation; never replace unknown lost demand with zero.
5. Compare observed-sales forecasts against a censoring-aware method on identical chronological holdout windows.
6. Report censored coverage, lost-demand bounds/estimates, interval coverage, and sensitivity to assumptions.


## 9. Expiry-aware waste exposure and cost-backed markdown ceiling (2026-12-24)

The current backend now includes `MerchantExpiryWasteOpportunityBuilder` and the seller endpoint `GET /api/seller/inventory/expiry-waste-opportunities`. The inventory UI in `eMarket.Web/src/Pages/inventory/InventoryPage.tsx` displays the lot-level results.

- Inventory lots now persist nullable `UnitCost` and `CostCurrency`; migration: `20261224120000_AddInventoryLotCost`.
- The builder estimates expected demand through each lot's expiry date from the latest 30-day observed product sales rate and applies FEFO ordering to estimate at-risk units.
- It reports known cost exposure for at-risk, expired, blocked, and storage-unverified quantities when unit cost is available.
- A markdown floor is calculated only when lot cost and current selling-price currencies match. The floor price is `unit cost / (1 - minimum gross margin)`; the returned discount is a maximum cost/margin-safe ceiling, not an optimal discount recommendation.
- Expired lots must not be sold or discounted. Blocked and storage-unverified lots are not markdown-eligible. Missing or mismatched cost data prevents the markdown ceiling from being calculated.
- The endpoint requires seller stock-management permission and validates that the active branch belongs to the requested business.

**Research limitations:** the sales-rate projection assumes recent sales continue unchanged until expiry. It does not model demand uncertainty, promotion response, price elasticity, cannibalization, disposal/markdown costs, customer substitution, or actual lot-specific sell-through. The output is an advisory risk estimate, not proof that waste will occur or that a discount will prevent it. `IsMeasuredWasteReduction` and `IsDiscountOptimized` remain false. Controlled experiments with observed prices, markdown exposure, sales and disposal outcomes are needed to estimate incremental benefit.

## 10. Current CI and real-data validation status (2026-12-24)

- PR #47 was merged as `879e99df79b20df286ad673474e922b4be335ab2`; PR-head CI run `51361438568` passed.
- The post-merge push run `51571300162` was cancelled during restore before build/tests. Several later push runs were cancelled during rapid sequential commits. The latest run observed during this audit was `51574585792` on commit `336fe695d83df122be03b40c7400dd2b88df3037`, still in progress at that moment. Re-check GitHub Actions before stating that the latest main commit passed CI.
- No authorized merchant dataset has yet been evaluated. The five CSV templates under `docs/research/templates/` cover daily sales, availability snapshots, lots, purchase orders, and unavailable demand. Actual model accuracy, censoring-aware real demand, achieved service level, and waste reduction remain unmeasured.


### Follow-up correction — FEFO simulation and latest CI (2026-12-24)

The expiry builder was further corrected to simulate daily demand depletion through successive expiry dates. A lot that expires earlier is no longer counted as available demand cover after its expiry date. The regression test `Build_does_not_count_expired_early_lot_units_as_demand_cover_for_later_lots` verifies this boundary. This remains a deterministic sales-rate simulation, not a calibrated expiry-demand forecast.

The latest backend main run `51575922583` completed successfully after a previous test-fixture failure was corrected on main. The frontend run `51574614596` for the latest UI commit completed successfully. Do not infer backend CI success from the frontend run or PR #47's earlier successful CI.


### Follow-up correction — product-level quality gating (2026-12-24)

The latest backend commits added product-level daily-sales diagnostics to `MerchantSalesDataQualityAnalyzer`: duplicate product/day rows, invalid product identity or negative units, dates outside the requested period, and reconciliation of product-level units to the sales summary. `MerchantAiAssistant.LoadFactsAsync` now passes these facts into the analyzer and calculates neither forecasts nor operational insights when Error-severity diagnostics exist; it also avoids the LLM explanation through the existing invalid-report guard. Unit tests were added in `MerchantSalesDataQualityAnalyzerTests`. This still cannot identify missing zero-sales product-days or inventory-censored demand without source availability history.


### Follow-up correction — variant-level expiry scope (2026-12-24)

The expiry-waste endpoint now excludes variant lots and base lots for any product that has variants. Current demand signals and product prices are product-level, not variant-level; applying a product-wide sales rate or price to one variant or to the base product stock of a variant-bearing product could misstate sell-through and markdown safety. The response reports the total count of all excluded lots, and the inventory UI explains the scope. Variant-aware recommendations must wait until variant-level sales history and variant-level selling prices are available and validated.

The latest backend main commit `fecc20f5acba6ea4770bbcfb708b586fff6d47ee` passed CI run `51575922583`, including build, tests, vulnerability audit, and production container build. The frontend merge commit `da8f2d3ae37b30cb85c854442c0ce0e5a9b5b318` passed frontend CI run `51576208114`.


### Follow-up correction — forecast missing-day assumption (2026-12-24)

The production sales query emits observed sales rows; the current forecast and backtest zero-fill absent product/day rows. The data-quality analyzer reports missing aggregate calendar-day rows as informational because it cannot distinguish true zero sales from missing source data. Therefore the zero-fill assumption is a known limitation, not evidence of confirmed zero demand. For a research-grade merchant evaluation, use the daily-sales export template with explicit zero-sales product-days and document the source's completeness guarantees; otherwise mark those product-days unknown and do not interpret the forecast metrics as fully validated.


### Final CI verification — 2026-12-24

Backend commit `fecc20f5acba6ea4770bbcfb708b586fff6d47ee` passed GitHub Actions run `51575922583`: build, unit/integration tests (including SQL Server migration and lot lifecycle integration), vulnerability audit, and production container build succeeded. Frontend merge commit `da8f2d3ae37b30cb85c854442c0ce0e5a9b5b318` passed run `51576208114` including type-check and production build.
