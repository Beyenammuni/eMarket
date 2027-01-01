# Pazora Retail Decision Engine — Repository Audit

**Audit date:** 2026-12-22  
> **Current verified snapshot — 2026-12-24.** The current backend implementation code snapshot is `fecc20f5acba6ea4770bbcfb708b586fff6d47ee`; later commits are documentation-only updates, including `e76556e`, `011a716`, and `eae0a46`; the current frontend snapshot is `6d1162c433580fef774558458001747e25c99b87`. GitHub inspection does not expose the developer's local working tree or prove that local changes are committed.
>
> **Current CI status:** backend mainline code run `51575922583` completed successfully, including build, unit/integration tests (SQL Server migration and lot lifecycle coverage), informational vulnerability audit, and production-container build. Frontend run `51576305940` completed successfully for the current frontend main commit. The documentation-only backend commits were pushed after the verified code run; they do not change application code.
>
> **PR #47:** merged into `main` (merge commit `879e99df79b20df286ad673474e922b4be335ab2`). Its PR-head CI passed; the current mainline CI result above also validates the merged code and subsequent implementation.
>
> **Already implemented:** merchant sales data-quality diagnostics and frontend display; chronological demand backtesting with daily and seasonal-naive baselines; an expanding-window empirical observed-sales interval; synthetic stockout-censoring research; production replenishment planning; lot-level cost capture; FEFO expiry-risk estimates; and a cost-backed maximum markdown ceiling.
>
> **Real-data boundary:** no authorized merchant sales/inventory dataset has been evaluated. The CSV templates under `docs/research/templates/` cover daily sales, availability snapshots, lots, purchase orders, and unavailable demand. Actual forecast accuracy, real stockout-censored demand, achieved service levels, optimized markdown performance, and measured waste/cost benefit remain unmeasured until a real dataset or pilot is available.
>
>
**Initial audit date:** 2026-12-22  
**Repository:** [Beyenammuni/eMarket](https://github.com/Beyenammuni/eMarket)  
**Branch inspected:** `main`  
**Scope:** Read-only inspection of the existing backend and its retail, merchant analytics, inventory, and nutrition capabilities.

## 1. Repository state and audit boundaries

- The connected GitHub account can access `Beyenammuni/eMarket`; the default branch is `main`.
- `docs/architecture/RETAIL_ENGINE_AUDIT.md` did not exist when checked.
- This audit describes the committed GitHub view of `main`. GitHub file access does **not** expose the local working directory, local uncommitted changes, or a trustworthy local `git status`. No claim is made that the developer's local checkout is clean or identical to this remote snapshot.
- No application source files were modified during this audit. This document is the only intended repository change.
- Previously reported local modifications must be preserved; do not reset, clean, checkout over, or replace local files as part of the next phase.

## 2. Existing architecture relevant to the engine

The repository is an existing .NET 10 multi-vendor grocery marketplace backend using Clean Architecture, CQRS/MediatR, EF Core, and SQL Server. The root README describes authentication, business/store management, catalog, inventory, cart/orders, subscriptions, payment abstractions, and admin APIs.

The retail engine should remain an application capability inside this solution. It should reuse the existing domain, repositories, authorization, persistence, and API contracts rather than introduce a parallel application or database.

## 3. Existing merchant analytics and operational signals

### Data access

`IMerchantAnalyticsRepository` already exposes:
- sales summary for a business and optional branch over a UTC period;
- daily sales;
- top products;
- product signals containing available stock, units sold in the last 30 days, and units sold in the previous 30 days.

`MerchantAnalyticsRepository` implements these operations using the existing EF Core context:
- Sales are restricted to the requested `BusinessId`, optional `BranchId`, date range, and the statuses Paid, Processing, Shipped, and Delivered.
- Reports reject mixed-currency aggregation rather than adding unlike currencies.
- Branch requests are checked against an active branch belonging to the requested business.
- Product signals use active, non-deleted products and branch inventory when a branch is selected.

### Existing application service

`MerchantAiAssistant` loads sales summary, daily sales, top products, and product signals sequentially because they share a scoped EF Core DbContext. It validates reconciled sales facts before building insights and asking the configured AI provider for a Turkish explanation.

### Existing deterministic operational rules

`MerchantOperationalInsightsBuilder` already produces:
- inventory product facts;
- out-of-stock and below-14-day-demand alerts;
- reorder suggestions based on the last 30 days' average demand;
- slow-mover signals;
- 30-day versus previous-30-day sales trends.

These are useful baseline rules, not a complete inventory optimization or replenishment engine. The 14-day target is a fixed heuristic, not a service-level or lead-time-aware policy.

## 4. Existing demand forecast and verified limitations

`MerchantDemandForecaster` currently:
- uses up to the last seven calendar days in the requested reporting period;
- fills missing sales dates with zero units;
- computes the average daily units and projects it over seven days;
- reports sample coverage and explicitly sets `AccuracyMeasured = false`.

The current forecast is a simple aggregate baseline. It is **not** a per-product forecast, does not model trend, seasonality, promotions, stockouts, lead time, or uncertainty intervals, and has no measured backtest accuracy. It must not be presented as a validated predictive model.

Existing unit tests cover seven-day sampling, requested-period boundaries, inventory facts, stock alerts, reorder estimates, and sales-fact reconciliation:
- `MerchantDemandForecasterTests`
- `MerchantSalesFactsValidatorTests`

## 5. Existing nutrition and smart-shopping capabilities

The repository already contains a substantial nutrition workflow:
- `NutritionProductSearchService` exposes nutrition facts, verification/source metadata, allergens, dietary classifications, price, and stock.
- `GetSmartBasketHandler` calculates basket nutrition and evaluates allergen/dietary compatibility only when the customer has active consent for the relevant personal profile.
- `GetSmartShoppingListHandler` aggregates recipe ingredients, resolves conservative product matches, checks package-unit compatibility, evaluates allergen/dietary compatibility, considers selected-branch stock, calculates package counts, and keeps totals separated by currency.
- The shopping-list flow explicitly reports unresolved items and incomplete totals rather than silently inventing matches or prices.

This functionality should be integrated through its existing services and policies. Do not create a second nutrition engine or duplicate consent/safety rules.

## 6. Important constraints and gaps before implementation

1. **Forecast granularity:** the current demand forecast is a single aggregate figure. Replenishment decisions require product-level demand history and forecasts.
2. **Forecast validation:** accuracy is explicitly unmeasured. A time-based backtest and baseline comparison are required before claiming predictive performance or enabling automatic decisions.
3. **Inventory semantics:** preserve the distinction between business stock and branch stock, and use available quantity (on-hand less reserved) consistently. Verify variant-level inventory semantics before aggregating branch inventory by product.
4. **Reorder policy:** replace fixed 14-day coverage only after lead time, review cadence, target service level, pack size/minimum order quantity, and supplier constraints are represented.
5. **Data quality:** sales history can be sparse or distorted by stockouts, missing product metadata, returns/cancellations, and changes to product identity. These need explicit quality flags before training or recommendations.
6. **Tenant isolation:** every query, cache key, feature, and result must retain business scope and optional branch scope. Do not rely only on UI filtering.
7. **Currencies and financial meaning:** never aggregate different currencies. Forecast unit demand separately from revenue, margin, commission, or cash-flow metrics.
8. **AI boundary:** AI may explain validated facts and recommendations; it must not invent data or be the authority for arithmetic, inventory availability, safety, or financial calculations.
9. **Existing marketplace/payment constraints:** `PRODUCTION_READINESS.md` documents unresolved multi-vendor order ownership and payment-provider production gates. The retail engine must not bypass those constraints or infer seller ownership from a JWT role alone.
10. **Local checkout state:** verify local Git status before any local implementation. Do not overwrite or discard any local modifications.

## 7. Recommended implementation plan

Proceed in small, testable increments within the existing solution:

### Phase 0 — local baseline and contract freeze
- Confirm the local repository path, current branch, and `git status --short` once.
- Compare only the files listed in this audit that are needed for the first implementation.
- Record current tests/build results before changing code.
- Preserve all existing local modifications.

### Phase 1 — retail data-quality layer
- Define explicit quality diagnostics for missing days, sparse history, stockout-censored demand, invalid timestamps, duplicate records, and product/branch scope.
- Add tests for each diagnostic.
- Keep diagnostics separate from source-of-truth sales and inventory records.

### Phase 2 — product-level demand baseline
- Build daily demand series per product and business/branch from the existing analytics repository.
- Add a transparent baseline (for example, moving average) with explicit forecast horizon and sample coverage.
- Keep the current aggregate forecast contract until API/UI consumers are migrated deliberately.
- Add deterministic unit and integration tests.

### Phase 3 — backtesting and model evaluation
- Use chronological train/test windows; never randomly mix future observations into training.
- Compare against a naïve baseline and report MAE, WAPE or another justified metric, with zero-demand handling documented.
- Store model/version, horizon, evaluation window, and metric definitions.
- Do not claim accuracy until repeatable evaluation results exist.

### Phase 4 — inventory decision engine
- Add lead-time-aware reorder point and safety stock only when the required inputs are available and validated.
- Respect branch available inventory, reservations, pack sizes, supplier minimums, and currency.
- Produce explainable recommendations with inputs and reasons; keep execution manual initially.

### Phase 5 — API and frontend integration
- Extend existing merchant analytics contracts and UI rather than creating duplicate dashboards.
- Show data coverage, forecast horizon, confidence/limitations, and recommendation rationale.
- Gate advanced capabilities through the existing seller-plan feature entitlement mechanism where appropriate.

### Phase 6 — controlled validation
- Run unit tests, SQL Server integration tests, tenant-isolation tests, and historical backtests.
- Start in read-only/advisory mode; no automatic purchasing or stock mutation until operational acceptance criteria are met.

## 8. First implementation task

Start with **Phase 1: data-quality diagnostics for merchant sales and inventory signals**. It is the safest next step because it improves the reliability of every downstream forecast and recommendation without replacing the existing business logic.

Before editing, inspect the local Git status once and compare the current local versions of:
- `src/eMarket.Application/AI/Merchant/MerchantAiAssistant.cs`
- `src/eMarket.Application/Common/IRepositories/IMerchantAnalyticsRepository.cs`
- `src/eMarket.Infrastructure/Persistence/Repositories/MerchantAnalyticsRepository.cs`
- `tests/eMarket.UnitTests/AI/MerchantDemandForecasterTests.cs`

Do not modify payment, checkout, subscription, nutrition-consent, or existing order-ownership logic as part of this first task.

## 9. Source files reviewed

- [README.md](../../README.md)
- [PRODUCTION_READINESS.md](../../PRODUCTION_READINESS.md)
- [MerchantAiAssistant.cs](../../src/eMarket.Application/AI/Merchant/MerchantAiAssistant.cs)
- [IMerchantAnalyticsRepository.cs](../../src/eMarket.Application/Common/IRepositories/IMerchantAnalyticsRepository.cs)
- [MerchantAnalyticsRepository.cs](../../src/eMarket.Infrastructure/Persistence/Repositories/MerchantAnalyticsRepository.cs)
- [MerchantDemandForecasterTests.cs](../../tests/eMarket.UnitTests/AI/MerchantDemandForecasterTests.cs)
- [MerchantSalesFactsValidatorTests.cs](../../tests/eMarket.UnitTests/AI/MerchantSalesFactsValidatorTests.cs)
- [NutritionProductSearchService.cs](../../src/eMarket.Application/Nutrition/Services/NutritionProductSearchService.cs)
- [GetSmartBasketHandler.cs](../../src/eMarket.Application/Nutrition/Basket/Queries/GetSmartBasket/GetSmartBasketHandler.cs)
- [GetSmartShoppingListQuery.cs](../../src/eMarket.Application/Nutrition/Recipes/Queries/GetSmartShoppingListQuery.cs)
- [PAZORA-REVENUE-MODEL.md](../PAZORA-REVENUE-MODEL.md)


## 10. Implementation progress — Phase 1

**Status:** Initial implementation committed to `feature/retail-data-quality-phase1`; review is pending.

Added:
- `src/eMarket.Application/AI/Merchant/MerchantSalesDataQualityAnalyzer.cs`: read-only diagnostics for reporting-period validity, daily aggregate reconciliation, duplicate/out-of-period daily rows, negative metrics, invalid/duplicate product facts, and calendar dates without sales rows.
- `tests/eMarket.UnitTests/AI/MerchantSalesDataQualityAnalyzerTests.cs`: focused tests for reconciled data, aggregate mismatch, duplicate dates, negative values, out-of-period rows, product-signal validity, and invalid UTC periods.

Important interpretation:
- Dates without sales rows are informational only. The existing analytics query groups records that exist; it cannot establish whether an absent date means zero demand or missing source data.
- The analyzer is not yet wired into the merchant API response or automatic purchasing decisions. Integration should be a separately reviewed step after tests pass.

Review:
- Draft pull request: [#35 — merchant sales data quality diagnostics](https://github.com/Beyenammuni/eMarket/pull/35).
- No merge to `main` has been performed.
- GitHub Actions has not reported a test run for the feature-branch commits at the time of this update. Run `dotnet test tests/eMarket.UnitTests/eMarket.UnitTests.csproj` from the local solution before merging.

## 11. Implementation progress — Phase 2

**Status:** Product-level demand baseline added on `feature/retail-product-demand-forecasting`; automated validation is still pending.

Added:
- `MerchantProductDailySales` and `GetProductDailySalesAsync` to the existing merchant analytics contract.
- A repository query that groups paid/fulfillable order-item quantities by product and calendar day while retaining the existing business, optional branch, reporting-period, and order-status filters.
- `MerchantProductDemandForecast` and `MerchantDemandForecaster.BuildProducts`, producing separate seven-day unit-demand estimates per product from up to seven calendar days in the selected reporting period.
- Product forecasts are zero-filled across days inside the selected sample, sorted by estimated units, limited to at most 100 products, and explicitly marked `AccuracyMeasured = false`.
- `MerchantAiAssistant` loads the product/day series sequentially on its scoped DbContext and includes the forecasts in its facts and response.
- `MerchantProductDemandForecasterTests` covers independent product forecasts, zero-sale days, short reporting periods, exclusion of rows before the selected period, negative units, and UTC-period validation.

Boundaries:
- This is a transparent moving-average baseline, not a trained or validated predictive model.
- It forecasts products with sales rows in the selected sample; it does not infer demand for never-sold or newly listed products.
- No inventory quantities, purchase orders, stock mutation, checkout, payment, subscription, or nutrition-consent logic was changed.
- The new repository query has not yet been executed against SQL Server in this environment. Verify EF Core translation and run the full unit/integration test suite locally or in CI before merging.
- Phase 1 remains in draft PR #35. This Phase 2 branch is based on the Phase 1 branch and its PR should target that branch until Phase 1 is reviewed and merged.

## 12. Implementation progress — Phase 3

**Status:** A deterministic chronological backtesting evaluator and focused unit tests have been added on `feature/retail-demand-backtesting`. Execution remains pending.

Added:
- `MerchantDemandBacktestEvaluator` evaluates product demand using rolling chronological windows. Training observations always precede the evaluation horizon; no random shuffling or future-data leakage is used.
- Defaults are seven training days, seven evaluation days, and a seven-day step. The evaluator requires complete UTC calendar-day boundaries and enough history for at least one full train/evaluation window.
- Metrics include MAE and WAPE for the moving-average forecast, plus a naïve last-observed-day baseline for comparison. WAPE is null when actual evaluation demand is zero rather than dividing by zero.
- Results are reported per product and in aggregate, with window counts and explicit data limitations.
- `MerchantDemandBacktestEvaluatorTests` covers chronological evaluation, baseline comparison, zero-actual WAPE handling, invalid date boundaries, insufficient history, and invalid/out-of-range facts.

Important limitations:
- This evaluator is a pure application-layer component and is not yet exposed through an API or merchant UI.
- Missing product/day rows are treated as zero demand, matching the current sales-facts source. This assumption can bias metrics if missing rows mean incomplete ingestion.
- Historical stockout-censored demand, promotions, holidays, product lifecycle changes, and supplier lead times are not modeled.
- Backtest metrics are not evidence of production accuracy until the tests execute and the evaluator is run against representative, tenant-scoped historical data.
- No inventory, purchasing, checkout, payment, subscription, or nutrition-consent behavior was changed.

Review:
- Phase 3 is stacked on Phase 2 and should target `feature/retail-product-demand-forecasting` until the earlier phases are reviewed and merged.
- Do not mark forecasts as validated or enable automated replenishment based only on this evaluator.

## 13. Phase 4 assessment — existing inventory/procurement decision engine

The repository already contains `PazoraUnifiedDecisionEngine` and `PazoraUnifiedDecisionService`; Phase 4 should extend this implementation rather than create a second replenishment engine.

Verified existing behavior:
- Uses branch-scoped daily demand observations for the selected products.
- Uses seven calendar days of sales and projects demand across the configured retail planning horizon.
- Uses branch inventory lots and their available quantities; excludes blocked, storage-unverified, unsafe, expired, and insufficient-shelf-life lots from eligible household allocation.
- Uses verified producer offers, available capacity, currency, local preference, unit price, and supplier lead time as an offer eligibility/ranking input.
- Produces procurement needs and uncovered quantities as advisory output; it does not create purchase orders or mutate inventory.
- Existing unit tests cover FEFO allocation, safety/expiry exclusions, verified producer capacity, zero-sales warnings, and the effect of household allocations on retail stock.

Correction made during this phase assessment:
- `PazoraUnifiedDecisionService` previously compared aggregate available branch inventory (`Quantity - ReservedQuantity`) with the sum of lot `QuantityRemaining`, which includes reserved units. The comparison now uses each lot's `AvailableQuantity` (`QuantityRemaining - ReservedQuantity`) so both sides use the same availability semantics.

Remaining gaps before calling this inventory optimization:
- Supplier `LeadTimeDays` currently acts as an eligibility cutoff; it does not extend the demand-coverage calculation or determine a lead-time-aware reorder point.
- No supplier minimum order quantity, order multiple/pack size, or per-product procurement terms are represented in `ProducerSupplyOffer`.
- The current target is a forecast-horizon demand quantity; there is no statistically derived safety stock or configurable service level.
- Open inbound purchase orders are not included in the stock position used by this decision engine.
- Forecasts still use a seven-day moving average and are not gated by real historical backtest performance.
- Historical demand during stockouts cannot be reconstructed from the current sales-only observations.
- The service must continue to enforce that selected branches belong to the requesting business through its authenticated caller/authorization boundary; branch IDs alone must never be treated as tenant authorization.

**Decision:** Do not add a parallel planner or invent MOQ, pack size, service-level, or supplier reliability values. The next safe Phase 4 slice is to model the missing procurement terms and inbound supply position explicitly, then add lead-time-aware safety stock with tests. Until those inputs exist, current procurement output remains advisory and should not trigger automatic purchasing.


## 14. Phase 4A — accepted inbound supply position (2026-12-22)

- Reused the existing `SupplierPurchaseOrder` aggregate; no parallel purchase-order model was introduced.
- The pure decision engine accepts explicit inbound purchase-order snapshots and reports eligible on-hand stock, inbound units, and total inventory position separately; inbound units reduce the advisory replenishment shortage.
- The existing `SupplierPurchaseOrder` lifecycle makes only outstanding quantities from `Accepted` and `PartiallyReceived` orders eligible as inbound supply. `Submitted`, `Rejected`, `Cancelled`, and fully `Received` orders must be excluded; received quantities already enter inventory through the receiving workflow.
- **Security boundary:** the current `PazoraUnifiedDecisionService` is also called by the customer unified-decision endpoint. It deliberately does not load or pass supplier purchase orders. Do not wire this data into the customer flow. A seller-only replenishment service/endpoint must first authorize the buyer business and prove each destination branch belongs to that business.
- This engine capability is advisory only: it does not create purchase orders, receive stock, or mutate supplier capacity.
- Supplier MOQ/pack-size terms are not present on `ProducerSupplyOffer`; no values are inferred. Lead-time-aware reorder point and safety-stock policy remain a subsequent slice because the current seven-day demand sample is not sufficient evidence for a production service-level promise.
- Validation status: deterministic tests were added for inbound subtraction and invalid snapshots, but no test/build execution is claimed. SQL Server query translation and seller tenant/branch authorization still require integration validation.


## 15. Phase 4B — supplier minimums and order multiples (2026-12-22)

- Added nullable `MinimumOrderQuantity` and `OrderMultipleUnits` to the existing `ProducerSupplyOffer` model. Null means the supplier has not declared that term; no default supplier policy is invented.
- Added persistence constraints and a nullable-column migration so existing offers remain valid without fabricated terms.
- Seller offer creation accepts the optional terms and the seller/B2B offer read models expose them.
- The pure decision engine now rounds an advisory quantity up to the supplier minimum and then to the declared order multiple. It skips an offer if the resulting quantity exceeds supplier capacity or the available procurement budget.
- The recommendation retains the selected supplier terms for explanation. It may suggest more than the immediate forecast shortage when MOQ/pack-size rules require it; this is explicit procurement behavior, not a silent cap.
- Existing offers with null terms retain their previous allocation behavior.
- Validation status: deterministic tests were added for nullable defaults, invalid values, MOQ/pack rounding, and insufficient capacity. Tests/build and migration execution have not been run in this environment.
- Lead-time-aware reorder points and safety stock are still not implemented. The existing seven-day history and unmeasured backtest results are not sufficient to claim a production service-level policy.


## 16. Phase 4C — seller-only lead-time replenishment planning (2026-12-22)

- Added a separate seller planning service and `GET /api/seller/ai/replenishment`; the customer unified-decision route and its service were not changed.
- The endpoint requires authentication, `Products.ManageStock` permission for the requested business, and active branches are always loaded by that business ID. A supplied branch must belong to the same business. The endpoint requires exactly one active branch per request so a supplier's shared offer capacity is not double-counted across multiple branch recommendations.
- Demand history uses 14–90 complete UTC calendar days (28 by default), filtered by the selected business, selected branches, and Paid/Processing/Shipped/Delivered orders. Missing product/day rows are explicitly zero-filled.
- Inventory position uses only available units from non-blocked, storage-verified, non-expired inventory lots, plus outstanding units from accepted/partially received purchase orders belonging to the buyer business and selected destination branches. Aggregate branch stock not represented by lots is surfaced as a warning and excluded rather than silently counted as safe stock.
- The deterministic calculator estimates average daily demand and sample standard deviation, then computes a continuous-review lead-time reorder point (without an added review-period buffer) and safety stock with a normal-approximation z-score for explicit 90%, 95%, 97%, or 99% target service-level inputs. It respects supplier MOQ and order multiples and reports supplier capacity shortfall rather than silently clipping the suggested quantity.
- Results are scenario-based per verified supplier offer, currency-matched to the product, and remain advisory. No purchase order is created and no inventory or supplier capacity is mutated.
- Important limitation: the selected service level is a planning target, not a measured achieved service level. The normal approximation has not been calibrated against historical service-level backtests and may be weak for intermittent/zero-inflated demand. No automatic purchasing is enabled.
- Tests were added for service-level z-scores, lead time, inbound supply, MOQ/pack rounding, capacity shortfall, zero lead time, and invalid inputs. Subsequent SQL Server query execution, anonymous authentication, missing-permission denial, and cross-business branch rejection coverage is documented in Sections 18–19. A populated end-to-end recommendation scenario against SQL Server remains outstanding.

- Stock reconciliation safeguard: eligible lot quantities are capped to aggregate branch available stock; untracked aggregate units are excluded and mismatches in either direction are surfaced as warnings.

- Further data limitations: demand and stock are aggregated at `ProductId` (not per variant); returns/post-sale adjustments are not deducted from unit demand. The calculation assumes fixed supplier lead time and independent daily demand observations.
- The CI workflow pull-request base filters were extended for the stacked retail-engine branches. Push triggers were left unchanged to avoid running the full SQL Server test workflow twice for each PR update.


## 17. CI findings and corrections (2026-12-22)

- The first full build exposed missing imports for the shared merchant analytics contracts in the Phase 1 analyzer and Phase 3 evaluator. Both source files now import `eMarket.Application.Common.IRepositories` explicitly.
- The subsequent build completed successfully.
- The full unit-test run then exposed an incorrect expected value in the existing chronological backtest test: the three training windows produce forecasts of 13, 14, and 28 units (55 total), not 56. The matching expected MAE and WAPE are 7.33 and 34.92%. The test expectations were corrected; the evaluator calculation was not changed.
- The corrected CI run completed successfully on commit `743718610e084e521af897892b807114f7b05bdf`: solution build succeeded, all 281 unit tests passed, all 3 integration tests passed, vulnerability audit step completed successfully, and the production Docker image build succeeded.

- CI pull-request base filters were propagated to the stacked retail feature branches so each stage can run the same .NET 10/SQL Server workflow when its PR is reviewed.


## 18. Phase 4C — endpoint and SQL Server integration coverage (2026-12-22)

- Added `MerchantReplenishmentAuthorizationTests`. The test starts the real minimal-API route mapping with ASP.NET authentication/authorization middleware and verifies an anonymous request receives HTTP 401 before the planner dependency is resolved.
- Added `MerchantReplenishmentSqlServerQueryTests`. It creates a disposable SQL Server database, applies the real EF Core migrations, inserts a synthetic active branch and branch-inventory row, and invokes the actual planning service.
- The SQL Server test executes the planner's branch, sales, inventory-lot, aggregate inventory, inbound purchase-order, active-product, and verified supplier-offer query paths. The synthetic inventory row supplies a ProductId to ensure the product and supplier-offer queries execute, but no matching Product or actual sales/lot/PO rows are inserted; therefore the expected recommendation list is empty.
- The SQL-backed test asserts that a branch belonging to another business is rejected and that a caller without `Products.ManageStock` is denied before planning proceeds.
- The first SQL-backed run exposed an EF Core SQL Server translation failure from `branchIds.Contains(x.BranchId.Value)`. Because the endpoint intentionally accepts exactly one branch, the service now uses scalar equality against `scopedBranchId` in the four branch-scoped queries. The subsequent SQL Server integration run passed.
- A populated SQL Server scenario in `MerchantReplenishmentSqlServerQueryTests` persists 14 days of paid orders, an active product, a verified supplier offer, eligible and blocked lots, and accepted/partially received purchase orders. It asserts demand statistics, lead-time demand, reorder point, eligible stock, inbound position, MOQ/order-multiple rounding, and supplier-capacity shortfall. The scenario passed in the successful CI run for PR #40 (run 51093778208).

## 19. Phase 4C — SQL Server query translation and CI verification (2026-12-22)

- The planner's branch-scoped queries compare the single selected branch directly with `scopedBranchId`. This avoids the EF Core SQL Server translation failure from a collection `Contains` over a strongly typed branch ID and matches the endpoint's one-branch-per-request contract.
- Latest full CI run on commit `fc8bf111ae0f31972fa247e3edb14c5a49ff7d37` passed: solution build, **281 unit tests**, **5 integration tests**, vulnerability audit, and production Docker image build.
- CI run: https://github.com/Beyenammuni/eMarket/actions/runs/51089877828
- The subsequent populated SQL Server scenario exercises the full recommendation calculation over persisted sales, stock, supplier offer, and inbound purchase-order data; it passed in PR #40 CI.

## 20. Populated SQL Server replenishment scenario (2026-12-22)

- Extended the disposable SQL Server planner integration test with real domain entities rather than raw test-only rows for sales, products, lots, supplier offers, and purchase orders.
- The fixture covers 14 complete days of paid sales (4 units/day), an active product, a verified TRY supplier offer (5-day lead time, 9 units available, MOQ 12, order multiple 5), 8 eligible lot units, 7 blocked lot units, 5 accepted inbound units, and 3 outstanding units from a partially received order.
- Expected calculation: average demand 4 units/day; lead-time demand and reorder point 20; eligible on-hand 8; inbound 8; inventory position 16; raw shortage 4; MOQ/order-multiple suggestion 15; supplier capacity 9; capacity shortfall 6.
- The test asserts the blocked stock warning and supplier scenario fields. It does not mutate inventory or create a purchase order through the planner.
- Validation: the populated scenario passed in PR #40 CI run 51093778208, including the SQL Server integration-test step. The same run completed solution build, vulnerability audit, and production Docker image build successfully.


## 21. Retail engine integration into main (2026-12-22)

- The six stacked retail-engine pull requests (#35–#40) were merged into `main` in dependency order using merge commits: data quality, product demand baseline, chronological backtesting, inbound supply position, supplier procurement terms, and merchant lead-time replenishment.
- Final `main` commit: `1ab8573fe41c09d4d208916047fac2c9d0327881`.
- Each PR head had a successful CI run before merge. The final PR #40 run (51093778208) included the populated SQL Server replenishment scenario and completed build, tests (281 unit and 5 integration), vulnerability audit, and production Docker image build successfully.
- The default `main` branch was verified to point to the final merge commit. No separate post-merge push workflow run was returned at the time of this update; do not represent that as a post-merge CI result.
- The replenishment endpoint remains advisory: it does not create purchase orders or mutate stock/capacity. Operational validation with real merchant data and measured forecast performance remain outstanding.



## 22. Daily-granularity demand backtesting and seasonal-naive baseline (2026-12-23)

- Extended `MerchantDemandBacktestEvaluator` without changing the existing window-total `MeanAbsoluteError`, `WapePercent`, last-observed-day baseline, or their definitions.
- Added daily MAE/WAPE for the seven-day moving-average forecast and last-observed-day baseline. Daily MAE scores each product-day observation in every chronological evaluation window; daily WAPE divides the sum of daily absolute errors by the sum of actual units over those same product-day observations.
- Added a seasonal-naive baseline that predicts each evaluation day using the corresponding weekday from the final complete training week, repeating that seven-day pattern for horizons longer than seven days. It is evaluated on exactly the same product-days and rolling windows as the other methods; it never reads actuals from within the evaluation window.
- Added both window-total and daily MAE/WAPE for seasonal naive. The window-total comparison is retained for consistency, but daily metrics are required to distinguish models when the horizon is seven days.
- Seasonal-naive metrics are explicitly unavailable when the training window is shorter than seven days; the evaluator does not reach outside the training window to obtain prior-week observations.
- Added unit tests for daily metric calculations, seasonal-naive window and daily metrics, short-training-window behavior, horizons longer than seven days (future-leakage guard), and zero-actual WAPE handling.
- This is an implementation change only. No real merchant data was supplied or evaluated by this change, and it does not establish commercial forecast accuracy. Historical stockout-censored demand remains uncorrected.
- Validation status: PR #45 (`https://github.com/Beyenammuni/eMarket/pull/45`) was merged on 2026-12-23. Its pull-request CI run 51346114303 completed successfully. This verifies the implementation and its automated tests; it does not establish real-merchant forecast accuracy.


## 23. Synthetic replenishment policy replay merged (2026-12-24)

- PR #47, [Compare periodic replenishment policies and baselines](https://github.com/Beyenammuni/eMarket/pull/47), was reviewed and squash-merged into `main`.
- Merge commit: `879e99df79b20df286ad673474e922b4be335ab2`.
- The PR changed 11 files and added a separate research-only replay path under `tools/Pazora.ResearchCatalog`; it does not alter production replenishment behavior or create purchase orders.
- `SyntheticReplenishmentPolicyReplay` compares periodic-review order-up-to `(s,S)`, fixed-order-quantity `(s,Q)`, and no-replenishment policies against the same V2 synthetic latent-demand sequence. Scenario comparisons vary lead time, initial stock, demand multiplier, and per-order supplier capacity.
- Reported outcomes include fill rate, lost sales, stockout days, average/ending on-hand inventory, orders, units ordered, supplier-capacity shortfall, holding cost, and outstanding pipeline.
- The replay explicitly rejects non-synthetic datasets and incomplete product-day histories. Its policy uses a fixed configured forecast and does not inspect future latent demand when placing orders.
- PR-head CI run 51361438568 completed successfully: build, test (including SQL Server migration and lot-lifecycle integration), informational vulnerability audit, and production container build all passed.
- The post-merge push CI run 51571300162 was queued when this audit update was prepared; it must be checked separately before claiming post-merge CI success.
- Scope limitations: this is a controlled synthetic simulator, not a historical merchant replay. It currently does not model MOQ/order multiples, per-order fixed costs, stochastic lead-time delays, perishability/expiry, returns, substitutions, or multi-echelon inventory. Average portfolio inventory is the sum of per-product average inventories, not a per-SKU normalized average.
- No actual merchant data was introduced by this PR. Commercial fill rate, forecast accuracy, waste reduction, and cost benefit remain unmeasured.


## 24. Merchant data-quality UI, backtest comparison, and uncertainty diagnostics (2026-12-24)

- `MerchantAiAssistant.LoadFactsAsync` now runs `MerchantSalesDataQualityAnalyzer` on the selected business/branch reporting facts and includes the resulting `DataQuality` report in `MerchantAiInsights`.
- The analyzer is evaluated before the legacy sales-facts validator. This allows reconcilable quality errors (such as daily/summary mismatches) to be returned as diagnostics rather than being discarded as a generic analytics failure. The assistant and chat avoid generating an LLM explanation when the report contains Error-severity diagnostics.
- `eMarket.Web` now types and renders the data-quality report, including severity, diagnostic code, message, affected-record count, calendar coverage, and the explicit warning that missing sales rows cannot be distinguished from true zero-sales days by the current source.
- The backtest frontend now displays daily MAE/WAPE for the moving-average, last-day-naive, and seasonal-naive baselines. It retains window-total metrics as secondary context.
- `MerchantDemandBacktestEvaluator` now adds an expanding-window empirical central 80% observed-sales residual interval. Calibration uses only residuals from completed earlier evaluation windows, requires at least seven prior residuals, and excludes prior-window days that are not yet historical at the current forecast origin. The report includes interval evaluation count, observed coverage, average width, and method description.
- This interval is an empirical uncertainty diagnostic for realized sales, not latent demand. It is not a calibrated probabilistic guarantee, and stockout censoring remains uncorrected.
- `SyntheticStockoutCensoringEvaluator` was added to the file-based `Pazora.ResearchCatalog` tool. It uses V2's explicitly simulated latent demand and realized sales to quantify censored product-days, lost-sales share, and the forecast error of a realized-sales-trained moving average against latent future demand. A latent-demand-history forecast is reported only as a non-deployable oracle diagnostic.
- The synthetic censoring evaluator rejects non-synthetic inputs, missing product/variant days, and inconsistent demand/inventory arithmetic. Its CLI command is `evaluate-stockout-censoring-v2`.
- The synthetic censoring evaluator does not make production stockout evaluation available. The production schema still has no historical branch/product availability snapshots or persisted failed-demand attempts. Consequently `StockoutCensoringEvaluated` remains false for merchant backtests.
- Validation state: frontend CI run 51572274770 passed for the backtest and interval UI. Backend CI for the newest stockout-censoring implementation was queued at the time of this audit update; check the latest run before treating the backend change as verified.
- No authorized merchant sales/inventory dataset was supplied or evaluated. Real-world stockout-censored demand, forecast uncertainty calibration, achieved service levels, and waste/cost benefit remain outstanding.


## 25. Current implementation and research-completion snapshot (2026-12-24)

This section consolidates the current implementation after the historical phase log above.

### 25.1 Data quality and merchant UI

- `MerchantSalesDataQualityAnalyzer.Analyze` is called by `MerchantAiAssistant.LoadFactsAsync` using the selected reporting period's sales summary, daily sales, top products, and product signals.
- Error-severity diagnostics prevent the assistant from generating an LLM explanation; the response still carries the quality report for the UI. The chat path also avoids an LLM call when the report is invalid.
- `eMarket.Web/src/api/merchant-ai.api.ts` defines the diagnostics contract. `src/Pages/businesses/MerchantAiPage.tsx` renders severity, code, message, affected record count, calendar coverage, and the missing-sales-row caveat.
- The analyzer now validates aggregate daily sales and product-level daily sales (duplicate product/day rows, invalid identities or negative units, out-of-period dates, and reconciliation to summary units). The assistant gates both product forecasts and the LLM explanation when Error diagnostics exist. It does not establish inventory freshness, physical-versus-recorded stock reconciliation, complete source ingestion, or historical stockout availability. Missing sales rows are informational because the current source cannot distinguish zero sales from absent data.

### 25.2 Forecast evaluation and uncertainty

- `MerchantDemandBacktestEvaluator` uses rolling chronological train/evaluation windows and reports window-total plus daily MAE/WAPE for moving average and last-day naive; it also reports seasonal-naive metrics on identical product-days.
- The evaluator adds an expanding-window empirical central 80% residual interval for **observed sales**. It requires at least seven earlier residuals and adds current-window residuals only after that window is evaluated. This is an empirical diagnostic, not a probabilistic guarantee and not an interval for latent demand. Product/day rows absent from the current sales source are zero-filled by the forecast/backtest; because the source cannot prove ingestion completeness, this assumption must be disclosed and checked against explicit zero-sales rows in a merchant export.
- `eMarket.Web/src/Pages/businesses/MerchantDemandBacktestPanel.tsx` displays daily baselines, product-level metrics, interval coverage, and width.
- `SyntheticStockoutCensoringEvaluator` in `tools/Pazora.ResearchCatalog` quantifies censoring only where V2 simulated latent demand is known. Its oracle comparator is non-deployable and must remain labelled synthetic.
- Production backtests still set `StockoutCensoringEvaluated = false`. Real evaluation requires historical branch/product/variant sellable-availability transitions and, where available, requested-but-unfulfilled demand.

### 25.3 Replenishment and inventory

- Production seller planning is exposed by `GET /api/seller/ai/replenishment` and uses branch-scoped observed demand, eligible lot stock, outstanding accepted/partially received inbound purchase orders, verified supplier offers, lead time, target service-level z-score, MOQ/order multiple, and supplier capacity.
- The planner is advisory only. A configured target service level is not evidence of achieved service level; the normal approximation has not been calibrated against actual merchant history and can be weak for intermittent demand.
- PR #47 adds a separate synthetic periodic-review policy replay for no-replenishment, fixed-order-quantity, and order-up-to policies. It is a research simulator, not the production planner and not evidence of commercial benefit.

### 25.4 Expiry, cost exposure, and markdown ceiling

- `InventoryLot` persists lot-level unit cost and currency. The corresponding migration is `20261224120000_AddInventoryLotCost`.
- `MerchantExpiryWasteOpportunityBuilder` simulates daily demand depletion through successive expiry dates using the recent 30-day sales rate and FEFO ordering, then reports at-risk units and known cost exposure. A regression test verifies that units from an earlier-expiring lot do not mask risk in later lots.
- When lot cost and current selling-price currency match, it calculates a minimum selling price consistent with the configured gross-margin floor and a maximum safe discount ceiling. Missing or mismatched costs prevent a markdown calculation. Expired, blocked, and storage-unverified lots are not markdown-eligible.
- `GET /api/seller/inventory/expiry-waste-opportunities` is branch- and business-authorized. The inventory UI calls it and shows lot risk, cost exposure, and the maximum safe discount. The endpoint excludes variant-specific lots and base lots for products that have variants because the sales-rate and current-price sources are product-level, not variant-level; applying those aggregates to variants would be an unsupported assumption. The UI surfaces the number of excluded variant-scoped lots. The existing general surplus endpoint/page remains a separate non-expiry-aware heuristic.
- This does not optimize a discount, estimate price elasticity or incremental sell-through, prove actual waste, or measure waste reduction. Those claims require controlled price/quantity observations and a holdout or pilot design.

### 25.5 Real-data readiness and blockers

Templates are available under `docs/research/templates/`:
- `merchant-daily-sales.csv`
- `merchant-availability-snapshots.csv`
- `merchant-lots.csv`
- `merchant-purchase-orders.csv`
- `merchant-unavailable-demand.csv`

A real-data run must preserve business/branch/product/variant scope, UTC timestamps, currency, source provenance, and authorization. It must validate duplicates, missing periods, returns/cancellations, inventory snapshots, receipts, and unavailable quantities before metrics are calculated. Customer-identifying fields must be excluded or pseudonymized.

**Not complete:** real merchant backtest, real stockout-censoring evaluation, calibrated forecast intervals, achieved service-level validation, optimized markdown policy, and measured waste/cost improvement. These cannot be completed from the public catalog or synthetic datasets. They require an authorized merchant dataset or a participating store pilot.

### 25.6 CI status boundary

- Backend implementation code snapshot `fecc20f5acba6ea4770bbcfb708b586fff6d47ee`: mainline run `51575922583` completed with **success**. The build, unit/integration tests (including SQL Server migration and lot lifecycle integration), informational vulnerability audit, and production-container build all passed.
- Current frontend snapshot `6d1162c433580fef774558458001747e25c99b87`: run `51576305940` completed with **success**.
- Documentation-only backend commits `e76556e` and `011a716` followed the verified backend code commit. They update the audit and validation records but do not alter application code.

## 26. Related-work positioning and final integration review (2026-12-24)

- Added [RELATED_WORK_AND_RESEARCH_POSITIONING.md](../research/RELATED_WORK_AND_RESEARCH_POSITIONING.md), a focused literature comparison covering retail forecasting, censored demand, integrated forecasting/inventory control, forecast utility, perishable-food planning, and recent stockout-annotated benchmark work.
- Research-positioning conclusion: the current implementation is an applied, auditable system-integration and evaluation contribution. It must not be described as a novel forecasting algorithm, an optimal replenishment algorithm, or a proven waste-reduction method.
- Frontend repository Beyenammuni/eMarket.Web: PR #32 (seller replenishment panel) and PR #34 (historical demand backtest panel) are merged. The current main version of MerchantDemandBacktestPanel.tsx already displays daily moving-average, last-day-naive, and seasonal-naive metrics plus the empirical observed-sales interval.
- Frontend PR #35 was closed as superseded, not merged. It was 17 commits behind main and proposed an older, less complete version of the backtest panel. The closure comment records that the mainline implementation is the source of truth.
- The backend mainline CI run 51575922583 completed successfully. The current audit records frontend main CI run 51576305940 as successful; the run details were not independently retrievable during this review, so retain the recorded status rather than claiming a new run was executed here.
- Follow-up implementation (2026-12-27): supplier purchase orders now snapshot an estimated arrival from the offer lead time and maintain append-only supplier ETA commitments. Replenishment paths count only accepted/partially received inbound quantities with a future ETA inside the relevant planning horizon; overdue, submitted, and out-of-horizon quantities are excluded. The original estimate remains distinct from supplier-confirmed ETA.
- Other explicit production limits remain: demand and stock are aggregated by ProductId, not variant; returns/post-sale adjustments are not deducted from demand; missing sales rows are treated as zero in backtests; historical stockout censoring is not evaluated; and expiry/markdown outputs are estimates/ceilings rather than measured waste or optimized price response.
- No authorized real merchant dataset has been supplied or evaluated. Batman Sanal Market remains an observed public catalog snapshot only. Synthetic V2 demand, stock, latent demand, and policy replay outputs must remain labelled synthetic.
- GitHub inspection cannot establish local uncommitted changes or local runtime behavior. A final local checkout/status and end-to-end seller-account smoke test remain required before claiming local deployment readiness.

## 27. Decision-engine hardening follow-up (2026-12-26)
- The first CI build exposed a pre-existing compile blocker in `JsonResearchDataStore`: `LoadSyntheticDemandSimulationOptionsAsync` was duplicated and the first copy lacked its closing brace. The duplicate was removed and the remaining method body closed correctly; this fix is included in the hardening branch.


- Merchant replenishment now withholds supplier scenarios when the complete-day lookback contains no observed sales. This prevents a zero-demand baseline from being presented as a supplier order recommendation merely because a verified offer exists. The response includes an explicit abstention warning; a verified offer is not described as missing in this case.
- When sales exist on fewer than six days, the planner now emits a low-coverage warning so the seller can distinguish a weakly supported scenario from a calibrated forecast. It does not claim a statistical confidence interval.
- Expiry exposure now abstains when a product has no units sold in the recent 30-day window: future-lot exposure and markdown outputs are marked as insufficient demand history rather than treating zero sales as proof that every unit will expire unsold. Inconsistent product-level sales totals across lots are rejected instead of silently taking the first value.
- The expiry builder's zero-sales path retains expired and storage-review safety states, but it does not produce an at-risk quantity, cost-at-risk estimate, or markdown ceiling for otherwise saleable lots without recent sales evidence.
- The expiry builder also rejects duplicate lot IDs explicitly before FEFO allocation, and rejects conflicting product-level sales totals across lots.
- The general surplus detector no longer reports every available unit as estimated excess merely because the latest 30-day sales count is zero while the previous period had sales. It now reports insufficient recent demand evidence, sets quantified excess to zero, and asks the merchant to verify feed completeness, stockout history, availability and expiry before acting.
- Surplus analysis now rejects duplicate product-signal rows and missing product names rather than producing duplicate or incomplete product recommendations.
- The SQL Server integration test now covers the zero-sales abstention path by cancelling the previously paid fixture orders and re-running the planner while the verified supplier offer remains present.
- Customer unified decision planning now validates selected branches through their owning business and requires both an active branch and an approved, active business. This matches the branch-discovery endpoint and prevents callers from bypassing that eligibility filter by submitting branch IDs directly.
- Both merchant replenishment and unified procurement now require supplier offers to belong to an approved, active supplier business in addition to being verified and having positive available capacity. The SQL Server integration fixture now creates an approved/active supplier business so this join is exercised.
- Unified decision demand history now uses the previous seven complete UTC calendar days, ending at midnight UTC for the current date. This removes the partial first/current-day observations that were previously mixed with zero-filled complete-day samples.
- Unified procurement now loads outstanding accepted/partially received supplier purchase-order units for the selected branch and buyer business, and passes them into inventory-position calculation. The later ETA follow-up below documents how each path now limits inbound quantities by arrival time.
- Both procurement paths now explicitly warn that verified supplier offers do not carry branch service-area coverage; the system cannot infer deliverability from the `IsLocal` flag.
- These code changes have been committed to a dedicated hardening branch. The new test has not yet been executed in this environment; CI and SQL Server integration results must be checked before merge.
- Historical gaps at this step (supplier approval, branch coverage and ETA have since been addressed): supplier-offer eligibility still needs an explicit active/approved supplier-business check; supplier delivery coverage is not modeled; inbound purchase orders have no expected-arrival date; returns and stockout-censored demand are not corrected; product variants are not independently forecast; and forecast/service-level calibration still requires authorized real merchant data.
- This follow-up does not change stock, create purchase orders, alter payment/checkout behavior, or claim measured reductions in waste or stockouts.


## Supplier ETA follow-up — 2026-12-27

- `SupplierPurchaseOrder.ExpectedArrivalAtUtc` snapshots the offer lead-time estimate; legacy orders are backfilled from their linked offer and creation timestamp.
- `SupplierPurchaseOrderEtaRevision` stores immutable supplier commitment changes. Revision 1 is retained as the first commitment for descriptive on-time completion metrics.
- Merchant replenishment time-phases accepted/partially received inbound units against each candidate offer's lead-time horizon. Unified procurement time-phases inbound units against the selected retail planning horizon.
- The Pro-gated supplier reliability endpoint reports sample counts, ETA coverage, first-commitment on-time completion rate, average completion delta, and average lateness. Fewer than three completed observations are explicitly marked insufficient; no supplier is labeled reliable from a small sample.
- Explicit supplier-offer-to-branch serviceability is now modeled and enforced in direct B2B order creation and both replenishment paths. Per-branch delivery capacity, coverage expiry/approval workflow, partial-shipment schedules, and quality/discrepancy claims remain unmodeled. `IsLocal` is not treated as proof of branch serviceability.
- CI run [52166220585](https://github.com/Beyenammuni/eMarket/actions/runs/52166220585) passed: build, 398 unit tests, 6 SQL Server integration tests, informational vulnerability audit, and production container build.


## Explicit supplier branch coverage follow-up — 2026-12-27

- Suppliers can declare an offer serviceable for a specific active buyer branch. Coverage is stored in `ProducerSupplyOfferBranchCoverages` and is not inferred from the offer's local flag.
- Direct B2B order creation requires active offer-to-branch coverage. Merchant replenishment filters by the selected branch and rechecks coverage transactionally before creating a PO.
- Unified procurement includes the serviceable branch set in each offer snapshot and cannot allocate a supplier offer to a branch outside that set.
- The SQL Server replenishment fixture now includes explicit coverage; unit tests verify branch-specific allocation isolation.
- CI run [52168020949](https://github.com/Beyenammuni/eMarket/actions/runs/52168020949) passed: build, 401 unit tests, 6 SQL Server integration tests, informational vulnerability audit, and production container build.


## Variant-scoped expiry analysis follow-up — 2026-12-27

- Expiry exposure now groups lots by product and variant. Variant demand rates are sourced only from 30 consecutive complete daily observations with matching reconciled branch closeouts.
- Missing variant sales days do not become zeros. Incomplete windows abstain; complete zero-sales windows are reported separately.
- Inactive variant lots are blocked from markdown recommendations. FEFO lot depletion is isolated per variant.
- Variant current price and lot-specific unit cost are used to calculate a gross-margin-preserving markdown ceiling. This remains a ceiling, not an optimized markdown.
- Base product lots for products with variants remain excluded pending a reliable mapping of base stock to variant demand.
- CI is pending for this variant-expiry follow-up.

## ETA verification — 2027-01-02

The archived [parallel audit](RETAIL_ENGINE_AUDIT.2026-12-27.md) predates this verification. Its statements about missing arrival timestamps and counting submitted orders are superseded here.

- Domain: SupplierPurchaseOrder.cs (46, 70) snapshots creation time plus offer lead days in ExpectedArrivalAtUtc. Supplier commitments can supersede that estimate.
- Infrastructure: SupplierPurchaseOrderConfiguration.cs (46) requires the timestamp. Migration 20261227210000 backfills it from offer lead time and falls back to creation time for unmatched rows.
- Application: MerchantReplenishmentPlanningService.cs (204–212, 320, 380–381, 428, 564–567) uses the supplier commitment first. The future inbound summary has no upper bound. Offer evaluation and order revalidation apply the offer lead-time limit. PazoraUnifiedDecisionService.cs (84–96) uses the requested retail planning horizon.
- Both paths consider outstanding accepted or partially received quantities. Submitted and overdue units are excluded from planning. An estimate does not establish a confirmed delivery date. The creation-time fallback can already be overdue, and a single order-level ETA cannot represent separate shipment schedules.

## 2026-12-27 implementation update — seller execution and plan caps

The active research branch now includes a seller-confirmed path from replenishment recommendations to B2B supplier purchase orders. The seller selects at most one supplier offer per product; the API rebuilds the recommendation, revalidates inventory position, open inbound orders, supplier identity/terms/MOQ/order multiple/capacity, and the active commission policy, then creates `Submitted` purchase orders in a serializable transaction. Supplier acceptance and a later receipt remain separate steps; recommendations and order submission do not mutate stock.

Only outstanding accepted or partially received quantities within the applicable future ETA window count toward planned inbound stock. The planner also runs chronological seven-day moving-average backtests for the top 100 products by observed sales volume and compares daily WAPE with last-day and seasonal-naive baselines. Order creation is blocked unless at least two evaluation windows exist, moving-average WAPE is available and no worse than the available naive baselines, and at least six selling days are observed. The live lead-time demand rate now uses the same latest-seven-day moving average as the evaluated forecast. This is a conservative historical baseline gate, not formal model calibration or a guarantee of future accuracy.

Seller plan limits are centralized and returned by `GET /api/seller-plans`: Free = 1 active branch, 3 active non-owner staff members, 50 active non-deleted catalog products; Pro monthly/annual = 10 active branches, 25 active non-owner staff members, 5,000 active non-deleted catalog products. Enforcement covers branch creation, staff addition, product creation, and product reactivation. Existing resources are not automatically disabled after downgrade; plan limits are currently code-defined rather than editable in the admin UI.

The real-data boundary remains unchanged: no authorized merchant dataset has been independently evaluated in this development session. The live seller endpoints can evaluate tenant-scoped order history when used by an authorized seller, but stockout-censored demand remains unresolved because historical availability transitions and failed-demand attempts are not yet persisted. See `docs/research/RETAIL_ENGINE_SELLER_PILOT_RUNBOOK.md` for pilot procedure and interpretation.
