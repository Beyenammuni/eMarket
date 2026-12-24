# Pazora Intelligent Retail Decision Engine — Technical Research Report

**Version:** 0.1 — evidence-bounded technical report  
**Status date:** 2026-12-24  
**Implementation repositories:** `Beyenammuni/eMarket`, `Beyenammuni/eMarket.Web`  
**Primary implementation branch:** `main`

> **Evidence statement.** This report distinguishes observed public catalog data, production application code, synthetic experiments, and unmeasured real-world outcomes. No authorized merchant sales/inventory dataset has been evaluated. Therefore this is a technical implementation and synthetic-experiment report, not a field-validated retail forecasting or waste-reduction study.

## Abstract

Pazora's Intelligent Retail Decision Engine is an applied decision-support capability implemented within an existing multi-vendor grocery marketplace. It connects merchant sales-data diagnostics and product-level chronological demand evaluation to advisory supplier-aware replenishment planning and lot-level expiry-risk visibility. The system also includes a separate research-only synthetic policy replay.

The production forecast evaluator compares a seven-day moving-average baseline with last-observed-day and seasonal-naive baselines using chronological product-day windows. It reports daily and evaluation-window error metrics and an expanding-window empirical residual interval for observed sales. The replenishment planner uses branch-scoped sales, eligible lot stock, outstanding accepted or partially received supplier orders, verified supplier offers, supplier lead time, service-level assumptions, minimum order quantities, order multiples, and supplier capacity. Lot-level expiry analysis uses FEFO ordering and known acquisition cost to estimate exposure and a margin-preserving markdown ceiling.

A public Batman Sanal Market catalog snapshot provides 1,269 products and 1,463 variants, but it contains no transaction ledger or historical inventory. Synthetic V2 data and policy replays support deterministic software and sensitivity checks only. Actual forecast accuracy, achieved service level, historical stockout-censored demand, waste reduction, and commercial benefit remain unmeasured. The defensible contribution is therefore an auditable, modular system integration and evidence-separation workflow, not a new forecasting or inventory-optimization algorithm.

## 1. Research objective and scope

The objective is to design and implement a practical, explainable retail decision-support capability for independent grocery merchants. It should help a seller understand:

- what sales history is sufficiently complete to analyze;
- what product-level demand estimates and historical forecast errors look like;
- when inventory may fall below a lead-time-aware reorder point;
- how current eligible stock and outstanding supplier orders affect inventory position;
- how supplier lead time, MOQ, order multiples, and capacity constrain recommendations;
- which tracked lots are exposed to expiry and what known acquisition cost is at risk.

The system is advisory. It does not create purchase orders or mutate stock through the replenishment planner.

### Research questions

1. Can merchant sales facts be checked and surfaced with explicit data-quality limitations before generating forecasts or AI explanations?
2. Can chronological, product-level forecast evaluation compare a transparent moving-average baseline with naive alternatives without future-data leakage?
3. Can a deterministic replenishment calculator combine demand variability, lead time, current eligible stock, inbound quantities, and supplier constraints in an explainable recommendation?
4. Can lot-level FEFO analysis expose expiry and known-cost risk without claiming an optimized markdown or measured waste reduction?
5. What additional evidence is required before the system's operational benefit can be claimed?

## 2. System design and implementation

The engine remains part of the existing .NET 10 marketplace solution and reuses its application, persistence, authorization, branch, inventory, order, and procurement models. The frontend is a separate React application.

### 2.1 Data quality and sales facts

The merchant data-quality analyzer checks reporting-period validity, daily and product-level sales reconciliation, duplicate product/day rows, invalid identities, negative quantities, and out-of-period records. Error-severity diagnostics gate product forecasts and AI explanations rather than allowing the assistant to explain unreconciled facts.

Missing product/day sales rows are surfaced as a limitation. The current sales query cannot prove whether a missing row means zero sales or incomplete source ingestion.

### 2.2 Demand forecasting and chronological evaluation

The production product-level baseline uses the recent seven calendar days in the selected period to estimate average daily units and project the next seven days. The forecast is explicitly not treated as validated merely because it is computed.

The backtest evaluator uses rolling chronological windows. Its documented default is:

- training window: 7 days;
- forecast horizon: 7 days;
- rolling step: 7 days.

It compares:
- seven-day moving-average forecast;
- last-observed-day naive baseline;
- seasonal-naive baseline using the corresponding weekday in the final complete training week.

It reports MAE and WAPE at both daily and evaluation-window granularity. Zero actual demand produces a null WAPE rather than division by zero. All methods are evaluated on matching product-day observations.

An expanding-window empirical central 80% residual interval is calculated for observed sales using residuals from earlier completed evaluation windows. At least seven prior residuals are required. Current-window actuals are added to calibration only after that window is evaluated. The interval is an empirical diagnostic, not a formal coverage guarantee, and it does not recover latent demand during stockouts.

The seller endpoint is:
- `GET /api/seller/ai/demand-backtest`

It requires authentication, business view permission, and the PRO MerchantAssistant feature. The endpoint accepts 14–366 complete UTC days, with a 90-day default.

### 2.3 Advisory replenishment

The seller planning endpoint is:
- `GET /api/seller/ai/replenishment`

The planner uses 14–90 complete calendar days of product-level sales observations and calculates demand average and sample standard deviation. It then uses a normal-approximation z-score for a selected target service level, supplier lead time, eligible on-hand stock, outstanding accepted/partially received inbound quantities, MOQ/order multiples, and supplier capacity.

The result is advisory. A configured target service level is an input assumption, not a measured achieved service level.

The planner conservatively caps eligible lot stock by aggregate available branch stock. It warns when aggregate and lot-tracked stock differ, when stock is blocked/unverified/expired, when no supplier offer is available, or when there are no recorded sales.

### 2.4 Expiry, FEFO, and markdown ceiling

Lot-level acquisition cost and currency are recorded when supplier receipts provide a verified cost snapshot or a cost is supplied during manual lot receipt.

The expiry-risk builder simulates demand depletion in FEFO order using a recent observed-sales rate and estimates remaining units and known acquisition-cost exposure at risk by expiry. When lot cost and current selling-price currency match, the system calculates a minimum selling price from a configured gross-margin floor and derives a maximum safe discount ceiling.

This is not price optimization. The system does not estimate price elasticity, incremental demand lift, handling cost, salvage value, or full write-off economics. Expired, blocked, storage-unverified, cost-unknown, or currency-mismatched lots do not receive a markdown recommendation. Variant-scoped lots and base lots for products with variants are excluded where product-level sales and price facts cannot justify variant-level estimates.

### 2.5 Synthetic policy replay

A separate research-only tool, `Pazora.ResearchCatalog`, replays periodic-review replenishment policies on V2 synthetic data. It compares no-replenishment, fixed-order-quantity, and order-up-to policies against the same simulated latent-demand sequence.

The replay reports fill rate, lost sales, stockout days, average and ending inventory, orders, units ordered, supplier-capacity shortfall, holding cost, and outstanding pipeline. It rejects non-synthetic inputs and incomplete product-day histories. The policy does not use future latent demand to make an order decision.

The simulator does not currently model all production constraints: MOQ/order multiples, fixed order costs, stochastic delivery delays, perishability/expiry, returns, substitutions, and multi-echelon supply are not represented in the current replay.

## 3. Data and provenance

### 3.1 Observed public catalog: Batman Sanal Market

The captured Shopify public catalog snapshot dated 2026-12-22 contains:

| Measure | Observed value |
|---|---:|
| Products | 1,269 |
| Unique product IDs | 1,269 |
| Variants | 1,463 |
| Unique variant IDs | 1,463 |
| Variants with SKU | 1,456 |
| Variants without SKU | 7 |
| Available variants | 1,375 |
| Unavailable variants | 88 |
| Variants with a price | 1,463 |
| Variants with compare-at price | 0 |

The catalog is useful for product/variant identity, product classification, published prices, and a point-in-time availability flag. It is not a sales ledger or historical inventory export. The `available` flag is Boolean, not a stock quantity. `updated_at` is a record-update timestamp, not proof of a price change or sale.

No sales, orders, inventory history, purchase-order history, supplier lead times, or lot/expiry history were present in this snapshot.

### 3.2 Synthetic V2 research data

The documented V2 synthetic research set contains 533,995 records across 1,269 products and 1,463 variants over 365 days, with three seeds and ten sensitivity scenarios. Its demand, inventory, replenishment, realized sales, lost sales, promotions, trends, and seasonality are simulated assumptions. These values must not be described as retailer observations.

### 3.3 Real merchant data status

No authorized merchant transaction/inventory dataset has been supplied or evaluated. The repository contains five CSV templates for:
- daily sales;
- append-only availability snapshots;
- lots and expiry/cost;
- supplier purchase orders and receipts;
- unavailable or partially fulfilled demand.

The preferred real evaluation window is 180–365 days; 90 days is an exploratory minimum subject to the chosen evaluation protocol. IDs should be pseudonymized and customer personal data excluded.

## 4. Synthetic sensitivity results

The following are deterministic calculator fixtures, not fitted scenarios or merchant observations.

### 4.1 Lead-time sensitivity under constant demand

Fixture: 28 days at 4 units/day, target service level 95%, eligible on-hand 8, accepted inbound 8, inventory position 16, supplier capacity 9, MOQ 12, order multiple 5.

| Lead time | Lead-time demand / reorder point | Raw shortage | Rounded suggestion | Capacity shortfall |
|---:|---:|---:|---:|---:|
| 3 days | 12 | 0 | 0 | 0 |
| 5 days | 20 | 4 | 15 | 6 |
| 7 days | 28 | 12 | 15 | 6 |

The example demonstrates that longer lead time raises the reorder point. MOQ and order-multiple rounding make suggested quantities discrete; supplier capacity is reported separately.

### 4.2 Service-level sensitivity under intermittent synthetic demand

Fixture: 28 alternating daily observations of 0 and 8 units, mean 4, sample standard deviation approximately 4.073, lead time 5 days, inventory position 16, MOQ 12, order multiple 5, supplier capacity 9.

| Target service level | Safety stock | Reorder point | Rounded suggestion | Capacity shortfall |
|---:|---:|---:|---:|---:|
| 90% | 12 | 32 | 20 | 11 |
| 95% | 15 | 35 | 20 | 11 |
| 97% | 18 | 38 | 25 | 16 |
| 99% | 22 | 42 | 30 | 21 |

The calculator responds to the selected z-score. The normal approximation may be weak for intermittent demand; this fixture tests deterministic sensitivity, not distributional validity.

### 4.3 Demand-level sensitivity

Using the same 28-day alternating pattern, lead time 5 days and 95% target service level:

| Synthetic daily pattern | Mean daily demand | Approx. daily sample SD | Reorder point |
|---|---:|---:|---:|
| 0 / 8 | 4 | 4.073 | 35 |
| 0 / 10 | 5 | 5.092 | 44 |
| 0 / 12 | 6 | 6.110 | 53 |

The example confirms that the calculator responds to both mean demand and variability.

### 4.4 Policy replay interpretation

The policy replay makes policy behavior observable across the same synthetic demand sequence and reports both service and inventory/cost proxies. No merchant-performance claim follows from these runs. Any reported fill rate, lost sales, or holding cost from this simulator must be labelled synthetic and tied to its exact scenario, seed, and policy configuration.

## 5. Validation and implementation status

### Verified in the committed repository

- Backend data-quality, forecasting, backtesting, replenishment, expiry-risk, and cost-ceiling components are present.
- Backend mainline CI run 51575922583 completed successfully, including build, unit/integration tests, informational vulnerability audit, and production-container build.
- The current audit records frontend main CI run 51576305940 as successful.
- Seller replenishment UI was merged in eMarket.Web PR #32.
- Seller historical backtest UI was merged in eMarket.Web PR #34.
- The current frontend mainline displays daily model/baseline comparisons and empirical observed-sales interval diagnostics. An obsolete duplicate UI PR #35 was closed as superseded.
- The synthetic policy replay was merged in backend PR #47.

The repository audit records SQL Server integration coverage for authorization, branch isolation, query translation, and a populated replenishment fixture. These tests use synthetic database fixtures; they do not constitute a real merchant trial.

### Not yet validated

- Forecast accuracy on actual merchant sales.
- Stockout-censored or latent demand on actual availability history.
- Achieved fill rate/service level in a real store.
- Historical policy comparison using actual orders, receipts, and inventory.
- Measured reduction in waste, holding cost, or lost sales.
- Optimized markdown response or incremental margin.

## 6. Limitations and threats to validity

1. **Sales are not always demand.** During stockouts, realized sales are censored. Production backtests currently report `StockoutCensoringEvaluated = false`.
2. **Missing rows are ambiguous.** The current sales source treats missing product/day rows as zero in the backtest, but cannot prove source ingestion completeness.
3. **Short baseline window.** A seven-day training window is transparent but may be inadequate for trend, seasonality, intermittent demand, holidays, and promotions. The current seasonal-naive baseline uses only the final training week.
4. **Normal approximation.** The replenishment safety-stock formula assumes a distributional approximation and independent daily observations; its target service level is not calibrated to achieved service.
5. **Product-level aggregation.** Demand and stock are aggregated by ProductId rather than variant. Variant-level decisions are not justified by the current data.
6. **Returns and adjustments.** Returns and post-sale adjustments are not currently deducted from historical unit demand.
7. **Inbound timing.** Supplier purchase orders persist creation, acceptance, and receipt timestamps but no expected-arrival timestamp. The planner includes outstanding accepted/partially received units in inventory position without time-phasing them against a verified delivery date.
8. **Inventory history.** Current inventory and lot records do not reconstruct historical sellable availability. Current stock timestamps are not a historical availability timeline.
9. **Expiry/markdown assumptions.** Expiry exposure uses observed sales as a demand proxy. The markdown ceiling preserves a configured gross-margin floor; it is not an optimized markdown or measured waste reduction.
10. **Synthetic replay scope.** The replay is a simplified policy simulator and omits several real procurement/perishability factors.
11. **External validity.** A public catalog from one independent retailer does not establish demand or inventory performance and does not support generalization to Turkish grocery merchants.

## 7. Research positioning and contribution

The current methods have substantial prior art. Related work includes retail forecasting reviews, Tobit/Kalman approaches to censored demand, integrated forecast-and-order learning, forecast-utility analysis using M5 data, and recent leakage-free end-to-end experiments on FreshRetailNet-50K.

The defensible contribution statement is:

> This work designs and implements a modular, auditable retail decision-support capability within an existing multi-vendor grocery marketplace. It connects product-level sales-quality diagnostics and chronological multi-baseline forecast evaluation to advisory supplier-aware replenishment planning and lot-level FEFO expiry-risk visibility. It explicitly separates observed retailer data, derived metrics, and synthetic policy experiments, and exposes the limitations caused by incomplete sales and historical availability records.

This is a system-integration and reproducible-evaluation contribution. It is not a claim of a new forecasting algorithm, an optimal inventory policy, or demonstrated commercial superiority.

A focused literature comparison is maintained in [RELATED_WORK_AND_RESEARCH_POSITIONING.md](RELATED_WORK_AND_RESEARCH_POSITIONING.md).

## 8. Final conclusion

The software implementation and its synthetic validation framework are substantially complete as a research prototype. The seller interface integration is present in the committed frontend mainline, and the backend implementation has a successful recorded CI run.

The research is **not field-validated**. The Batman catalog supplies real catalog facts only. The synthetic datasets and policy replays support implementation verification and controlled sensitivity analysis, not actual merchant accuracy, achieved service, waste reduction, or cost savings.

Accordingly, the current defensible deliverable is an evidence-bounded technical report and reproducible synthetic study. To claim real operational performance, the next indispensable step is an authorized historical dataset or a controlled pilot from one independent store. If local merchant data remain unavailable, a public stockout-annotated benchmark such as FreshRetailNet-50K may be evaluated as a separately labelled external benchmark, not as a substitute for local field evidence.

## References

See [RELATED_WORK_AND_RESEARCH_POSITIONING.md](RELATED_WORK_AND_RESEARCH_POSITIONING.md) for the focused bibliography and research comparison, including DOI and dataset links.
