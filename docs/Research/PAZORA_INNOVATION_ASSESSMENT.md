# Pazora | Retail Decision Engine research assessment

**Recommendation for BİGG** — develop a research proposal and obtain a pilot partner. Evidence supports feasibility of an advisory system. Incremental technical novelty, commercial benefit and performance on Turkish merchant data remain unproven. This is a technical assessment, without a systematic patent search or program eligibility determination.

## Which decision does the code actually make?

At backend 13eaa39, Program.cs:138–141,222–232,260 under src/eMarket.Api registers several distinct paths. Paths below are relative to src/eMarket.Application/AI unless specified. The seller endpoint Inventory/MerchantReplenishmentEndpoints.cs:12–113 under the API Endpoints directory requests a branch plan and separately accepts selected orders. The browser renders both planner and historical report in eMarket.Web/src/Pages/businesses/MerchantAiPage.tsx:153,177. A seller must select an offer. Plan generation alone does not place a purchase order.

The candidate contribution is a **decision to withhold a purchase order** when the evidence supporting quantity is weak. It combines closeout reconciliation, event-confirmed unmet demand, availability sampling, comparative forecast error and physical supply checks. This could matter to a small store that cannot distinguish a quiet Tuesday from a broken download or a sold-out shelf. The useful research question is whether the combination lowers downstream cost at an acceptable rate of deferral. Each component has recognizable prior art. No superiority follows from combining them.

### Capability review

P = DecisionEngine/MerchantReplenishmentPlanningService.cs, C = DecisionEngine/MerchantReplenishmentCalculator.cs, V = DecisionEngine/MerchantVariantDemandForecastService.cs, U = DecisionEngine/PazoraUnifiedDecisionEngine.cs, E = Merchant/MerchantDemandBacktestEvaluator.cs. “Integrated” means code reachable in this snapshot, without claiming a field deployment.

|Capability|Evidence and limits|Assessment|
|---|---|---|
|1 Demand|P:342–385 uses the most recent seven complete days for level. U:99–131 uses seven calendar days × horizon. V:135–174 separately forecasts observed units. No external accuracy claim.|Integrated|
|2 Adaptive model selection|P:652–705 compares moving average to last-day and weekly rules. Failure locks the action. The winning baseline is never selected as a replacement.|No adaptive selector demonstrated|
|3 Sufficiency|P:73–130,342–366 requires reconciled complete product dates for validation. C:43–68 rejects gaps, duplicates, negatives and unsupported terms. Six positive days are a heuristic. A fully observed zero differs from an omitted row.|Integrated|
|4 Censoring|P:133–176,297–304,342–352 adds explicitly unavailable units to observed units for scenarios. Merchant/MerchantStockoutIntervalReconstructor.cs:8–64 bounds gaps between samples. Suspected censoring locks execution. A snapshot cannot identify all lost sales. No validated latent-demand estimator demonstrated.|Partial|
|5 Inventory|C:70–114 uses sample deviation, normal z × deviation × √lead time, rounded demand and stock position. P:354–385 uses the lower of eligible lots and aggregate availability plus due inbound. Constant lead time, no proof of achieved service.|Integrated heuristic|
|6 Procurement|P:365–386,490–615 checks currency, terms, multiples, MOQ, capacity and arrival. It rebuilds and rechecks before writing. Shortfalls are reported. No joint budget, stochastic supplier or truck optimizer demonstrated in this path.|Integrated|
|7 FEFO / expiry|Merchant/MerchantExpiryWasteOpportunityBuilder.cs:47–92 sorts lots then simulates consumption until expiry. Separate SQL lifecycle test covers allocation and restoration. P does not establish shelf-life feasibility for all future arrivals.|Partial|
|8 Markdown|Merchant/MerchantSurplusOpportunityBuilder.cs:55,89–103 suggests review. No live price-response estimation, margin-constrained discount solver or measured price lift found.|Advice only|
|9 Waste|Expiry/surplus signals and write-off history exist. Neither unsold inventory nor a risk score is measured waste avoided. No linked controlled intervention outcomes.|Partial|
|10 Branch|P:42–66 scopes business, branch and permission. Customer unified service:62–82 uses order-derived history. No transfer or network optimization established.|Integrated|
|11 Product / variant|P:95–105,135–140 targets product rows. V:50–83,111–174 gates variant coverage and flags recorded events. No equivalent PO validation for variants or sampled-availability parity established.|Partial|
|12 Calendar|E:152–165 repeats the prior week. V2 generator has trend, promotions and weekday parameters. No fitted holiday/promotion adjustment demonstrated in the live mean.|Partial baseline only|
|13 Uncertainty|E:119–150,167–175 uses prior dated residuals, minimum seven points and 10/90 percentiles. Empirical coverage and width describe historical errors. No conditional coverage guarantee or integration into order sizing shown.|Partial|
|14 Abstention|P:411–450,499–510,667–705 rejects incomplete, thin, censored or uncompetitive cases. Four evaluations require at least 35 days. Baseline tie at zero corrected in 022d1aa. Errors are rounded, so retain precision in future threshold studies.|Integrated|
|15 Explainability|P:430–469,633–705 provides quantities, warnings, windows, comparative WAPE and lock reasons. No immutable versioned decision-to-outcome log demonstrated.|Partial|
|16 Feedback|Receipts and stock records are useful observations. No validated link between recommendation, acceptance, counterfactual, expiry and realized cost or feedback retraining found.|Unproven|

Six capabilities integrated, eight partial and two undemonstrated. This counts implementation scope only.

## Data lineage and validity

* docs/retail-data/README.md:3–20 describes 43 public listings. No transaction history, supplier reliability or redistribution license can be inferred. The CLI demo fixture is a separate two-product input. Nine files in docs/research/templates have headers only. Do not infer merchant adoption.
* P:19–21,62–130 uses paid, processing, shipped and delivered orders dated by creation, with imported observations taking precedence. Reconciled gross UnitsSold feeds this target. ReturnedUnits is projected but not deducted. Confirm gross versus net and end-of-day timezone with merchants. Cancelled orders are outside that status set. Reconstruct status as known at the forecast origin for historical evaluation, including later reversals. Write-offs are outside this sales query.
* P:268–284 selects up to 100 series by volume across the period. This is retrospective selection. Forecast windows themselves use prior dates, but the cohort can favor future winners. Freeze eligibility before each origin. Keep business, branch, product and variant keys stable through substitutions and catalog changes.
* Historical dashboard uses order groups without a closeout calendar. E:108–115,131–134 defaults absent dates to zero. Unlike the stricter planner, it cannot distinguish a feed outage from no sales. Unified household planning uses order lines and can withhold when genuine zero days have no row. Validate each path separately. Nutrition scoring must remain independent.
* docs/research/fresh-retail-validation/DATASET_SOURCE_AND_LICENSE.md:5–22 declares FreshRetailNet-50K v1.0, Dingdong-Inc, CC BY 4.0. Retain attribution and verify the actual downloaded release, hashes and terms. REGRESSION_ANALYSIS.md:25–31,117–145 reports train March 28–June 25 and evaluation June 26–July 2, 2024. The repository includes aggregate analyses, not the source Parquet needed by analyze_stockout_regression.py:50–52,208–213. Across 19 analysis CSVs row widths were consistent. within_series_train/eval contain 49,912 and 44,126 rows. These are selected summaries, not a balanced panel. Reported coefficients for products 267 and 4 cannot establish policy lift. Stockouts are endogenous and latent sales are unobserved. Repeated evaluation-set exploration requires a fresh locked test set.

## Reproduced synthetic experiment

From the repository root build Release and run `python docs/Research/reproduce.py`. [Raw scores](benchmark.txt) include RMSE, signed forecast-minus-actual bias and MASE. This script scores offline reference rules and checks WAPE against the existing CLI. It adds no production forecaster. tools/Pazora.ResearchCatalog/Program.cs:51–78,124–155 dispatches V2 generation, scoring and replay. SyntheticStockoutCensoringEvaluator.cs:85–104 under Services uses simulated latent demand for evaluation and an infeasible oracle training comparator.

Two demo products, three product/variant series, 180 days from January 1 through June 29, 2025. Each seed has 540 simulated series-days. Each series has 24 non-overlapping seven-day evaluations after seven days of training, 504 daily targets per scenario. Compare rules within rows only. Change daily replenishment from five to one with all other sample settings fixed. No promotions in this configuration. Percentages below are pooled daily WAPE against synthetic latent units.

|Supply / seed|Censored days|Last|Weekly|Mean 7|Oracle mean|Mean 7 MAE|Bias|
|---|---:|---:|---:|---:|---:|---:|---:|
|5 / 17|0|71.22|72.25|56.92|56.92|1.323|0.024|
|5 / 42|0|67.54|72.98|56.92|56.92|1.287|0.012|
|5 / 97|0|69.50|71.39|56.56|56.56|1.243|−0.006|
|1 / 17|302|66.35|67.81|64.63|56.92|1.502|−1.210|
|1 / 42|308|66.58|65.79|62.43|56.92|1.412|−1.151|
|1 / 97|300|67.24|66.79|62.79|56.56|1.380|−1.087|

Mean 7 wins against both simple references here yet underestimates by over one unit per series-day under constrained supply. The oracle gap measures sensitivity to censoring, not recovery performance. MASE uses within-training daily first differences, excluding zero denominators, so compare only on the same support. Only 273–336 of 504 stressed targets have a defined scale. Do not compare this WAPE with window-total dashboard WAPE.

The separate fixed-input (s,S) replay on simulated latent demand yielded fill rates 83.69%, 85.56%, 86.28%, lost units 204, 177, 164 and 105, 94, 98 stockout series-days out of 540. Holding costs 13.14, 13.00 and 13.67 are model units. See docs/research/SYNTHETIC_REPLENISHMENT_POLICY_REPLAY.md:5–30. The replay replaces generator replenishment. These numbers cannot validate the live planner. No field service rate, interval coverage, gross margin or waste savings were measured. Three related seeds do not establish significance.

## Prior art and experiment required for a defensible contribution

|Comparison|Specific overlap and discriminating test|
|---|---|
|[Croston 1972](https://doi.org/10.1057/jors.1972.50), SBA and TSB|Intermittent size and arrival estimates. Compare sparse series separately, including obsolescence. Six selling days is a gate, not a solution to intermittency.|
|[FreshRetailNet-50K](https://arxiv.org/abs/2505.16319) and censored newsvendor models|Existing stockout annotations and latent-demand research preclude a broad recovery claim. Compare observed only, event counts, bounded intervals and a published censoring baseline.|
|[FFORMA](https://doi.org/10.1016/j.ijforecast.2018.12.004) and contextual selection|Forecast combination and feature-dependent selection preexist. Compare the fixed gate with best training-only candidate, ETS, seasonal naive and a pooled count model.|
|[Conformal prediction](https://arxiv.org/abs/2107.07511) and probabilistic forecasts|Historical residual bands alone do not establish calibration under drift. Measure pinball loss, interval score, coverage and width by horizon and stockout regime.|
|Classical reorder point, base stock, FEFO and perishable newsvendor|Compare the same demand estimate under fixed reorder, age-aware stock control and constrained supplier terms. Model markdown elasticity and salvage cost separately.|
|[Clark–Scarf](https://doi.org/10.1287/mnsc.6.4.475) and [Smart Predict, then Optimize](https://doi.org/10.1287/mnsc.2020.3922)|Branch filtering and predict-then-order do not establish multi-echelon allocation or training on decision loss. Compare realized cost under equal capacity, review frequency and fallback labor.|

**Proposed preregistration.** Secure authorized timestamped POS, closeouts, adjustments, lot expiry, receipts, prices, promotions and rejected demand. Record point-in-time availability, not future reconciled facts. Split chronologically with lead-time embargo and hold out merchants. Freeze preprocessing, series cohort and model choices before final scoring. Compare a manual fallback and identical forecasts with each gate removed separately in offline replay. Never disable production safeguards. Include missing-feed, cold-start, intermittent, long-lead and promotion strata.

Primary outcome should be total cost per store-week including lost margin, holding, spoilage, emergency fulfillment and deferral labor. Constrain fill rate and track accepted versus deferred decisions, cycle service, stockout duration, waste kg and cost, gross margin and override frequency. Use paired store-block bootstrap intervals and prespecified practical effect and noninferiority margins. Size the trial from pilot variance. Validate in shadow mode, then randomized matched stores or staggered rollout with pre-period and concurrent controls. Retain versioned decisions, outcome windows and data licenses. A result that improves error while increasing total cost rejects the business hypothesis.

**Funding position.** Plausible applied R&D if the team can show that evidence-dependent abstention improves cost versus coverage under incomplete data. At present the strength is engineering integration. Partner access, counterfactual validity, rare-event power, selection bias and economic evaluation remain substantial risks. No claim of novelty, patentability or acceptance.
