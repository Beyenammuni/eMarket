# Pazora Demand and Replenishment Validation

**Status date:** 2026-12-23  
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
2. **Strengthen baselines:** add a seasonal-naive comparator (same weekday from the prior week) alongside the current last-day naive baseline. Compare every model on identical rolling windows.
3. **Interpret stockouts:** acquire historical on-hand/availability and inbound receipt history. Sales-only data are censored when stock is unavailable; zero sales must not automatically be interpreted as zero latent demand.
4. **Validate replenishment:** evaluate stockout rate, fill rate/service level, excess inventory, and capacity shortfall on a chronological holdout or replay using actual historical inventory and receipts. A requested service-level percentage is not evidence that the achieved service level met that target.
5. **Publish the experiment report:** document dataset provenance, data cleaning, train/test windows, baseline definitions, metrics, scenario assumptions, confidence/uncertainty, and limitations. Separate observed, derived, and simulated values in every table.

## 6. Current conclusion

The software now contains a product-level moving-average forecast, a chronological backtest evaluator and seller API, and an advisory lead-time replenishment calculator. Synthetic sensitivity examples can verify expected calculator behavior. **Actual merchant forecast accuracy, actual service-level performance, and real-world replenishment benefit remain unmeasured until authorized historical sales and inventory data are evaluated.**
