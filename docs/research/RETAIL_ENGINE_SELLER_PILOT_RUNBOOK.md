# Pazora Retail Intelligence — Seller Pilot and Purchase-Order Guardrails

**Status:** implementation added on `feat/research-demand-simulation-v2`; CI and a tenant-backed pilot run are required before production activation.

## 1. Seller-confirmed purchase orders

The seller replenishment panel now supports selecting one supplier offer per product and converting the selected recommendations into supplier purchase orders.

The API does not trust quantities, unit prices, or supplier details from the browser. It recalculates the plan on the server and verifies:

- The seller is authenticated and has stock-management permission for the business and branch.
- The business has the active `AI.DemandForecasting` plan entitlement.
- The selected product and offer still belong to the current plan.
- At least six selling days are observed in the selected history window.
- The product passes the chronological forecast-baseline gate described below.
- Current eligible stock and open inbound purchase orders have not changed since the plan was generated.
- The supplier is active, approved, and its offer is still verified.
- Supplier identity, unit price, currency, lead time, MOQ, order multiple, and remaining capacity have not changed.
- No more than one supplier is selected for the same product in one batch.
- The active B2B commission policy exists.

Creation is performed in a serializable transaction. A successful seller confirmation creates a `Submitted` B2B supplier purchase order. The supplier must still accept it. Receiving the goods is a separate operation that creates the inventory lot and updates branch stock. No inventory quantity is changed by the recommendation or order-submission operation.

Submitted, accepted, and partially received orders are included in the inbound inventory position to reduce duplicate recommendations. Their arrival is not guaranteed; the UI and API continue to disclose that no verified expected-arrival date exists.

## 2. Historical forecast gate

For each product in the top 100 sales-volume products in the selected branch/window, the planner evaluates chronological seven-day moving-average forecasts against:

- Last-observed-day naive baseline.
- Same-weekday-prior-week seasonal-naive baseline.

The comparison uses identical chronological product-day windows and daily WAPE. Purchase-order selection is enabled only when:

1. At least two complete evaluation windows are available.
2. The moving-average daily WAPE is available.
3. At least one naive baseline WAPE is available.
4. Moving-average WAPE is no worse than every available naive baseline.
5. At least six selling days are observed in the full planning window.

The live lead-time demand rate uses the most recent seven-day moving average, matching the moving-average training window used by the backtest. The longer lookback remains the source for the demand-variability estimate.

This is a conservative historical baseline screen, **not proof of future forecast accuracy or formal model calibration**. It does not recover latent demand during stockouts. Missing product/day sales rows are still treated as zero by the backtest, and stockout-censored observations, returns, promotions, holidays, and product lifecycle changes remain limitations. A seller should review the historical metrics and the supplier terms before submitting an order.

## 3. Seller plan usage limits

The current application limits are:

| Resource | Free | Pazora Pro monthly / annual |
|---|---:|---:|
| Active branches | 1 | 10 |
| Active staff members (owner excluded) | 3 | 25 |
| Active, non-deleted catalog products | 50 | 5,000 |

The same limits are returned by `GET /api/seller-plans` and are enforced server-side when creating/reactivating branches, adding staff members, creating products, and reactivating products. The branch limit counts active branches; the staff limit counts active non-owner members; the product limit counts active non-deleted product records (not variants).

The caps are currently centralized in application code and keyed by `FREE`, `PRO_MONTHLY`, and `PRO_ANNUAL`. They are not yet editable from the admin plan-management UI. Existing resources are not automatically disabled if a business is downgraded; new creation/reactivation is blocked once the applicable cap is reached.

## 4. Real merchant validation

The planner and demand-backtest endpoint read tenant-scoped seller order history at runtime. The current repository does not contain an authorized merchant dataset that can be independently run or audited in this development session. Synthetic simulation results and public product catalogs are not substitutes for merchant sales, availability, receipts, or supplier terms.

For a pilot:

1. Use a seller-owned business and branch with at least 28 complete UTC days of order history where possible.
2. Open the seller AI demand/backtesting panel and record the selected business, branch, UTC period, products, evaluation windows, daily MAE/WAPE, last-day baseline WAPE, seasonal-naive WAPE, and limitations.
3. Open the replenishment panel and review the per-product historical baseline status, sales-day coverage, stock, inbound orders, supplier lead time, MOQ, order multiple, capacity, and estimated order total.
4. Select only recommendations that pass the gate. Review the estimated total and submit.
5. Confirm the supplier sees the submitted order and can accept/reject it. Verify that stock changes only when a receipt is recorded.
6. Retain an access-controlled, customer-redacted pilot report. Do not copy bearer tokens or customer-identifying data into issues or research documents.

A real stockout-aware calibration study still requires append-only historical sellable-availability transitions and/or failed-demand observations. The current database cannot reconstruct historical availability from today's inventory quantity or its last-updated timestamp.
