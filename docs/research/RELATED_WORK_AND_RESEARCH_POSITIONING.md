# Related Work and Research Positioning — Pazora Retail Decision Engine

**Review date:** 2026-12-24  
**Repository:** `Beyenammuni/eMarket`  
**Scope:** Literature positioning for the existing retail decision-support capabilities. This is a focused review, not an exhaustive systematic review.

## 1. Executive assessment

The current Pazora implementation should **not** be presented as a new forecasting algorithm, a new inventory-optimization algorithm, or a proven waste-reduction method.

Its defensible contribution is presently an **applied software and evaluation architecture** inside an existing multi-vendor grocery marketplace. It brings together:

1. Product-level sales diagnostics and chronological forecast evaluation with moving-average, last-day-naive, and seasonal-naive baselines.
2. An expanding-window empirical residual interval for **observed sales**, with explicit limits when sales are censored by stockouts.
3. Advisory, branch-scoped replenishment calculations that account for eligible lot stock, inbound accepted/partially received purchase orders, supplier lead time, target service-level assumptions, MOQ/order multiples, and supplier capacity.
4. Lot-level FEFO expiry-risk and known-cost exposure, with a cost/margin-based maximum markdown ceiling rather than a claim of optimized markdown pricing.
5. Reproducible synthetic policy replay and sensitivity experiments, explicitly separated from retailer observations.

These are useful capabilities, but their individual methods have substantial prior art. The research contribution must therefore be framed around **traceable integration, explicit evidence boundaries, and reproducible evaluation**, unless further experiments establish a stronger methodological contribution.

## 2. Related work

| Research stream | Representative work | Relevance to Pazora | Position and gap |
|---|---|---|---|
| Retail forecasting practice | Fildes, Ma & Kolassa (2022), *Retail forecasting: Research and practice*, International Journal of Forecasting 38(4), 1283–1318. [DOI](https://doi.org/10.1016/j.ijforecast.2019.06.004) | Establishes product/store-level forecasting challenges, promotions, operational granularity, and the evidence limitations around complex methods. | Moving averages and naive baselines are appropriate transparent comparators, not a novel forecasting contribution. |
| Forecasting with lost-sales censoring | Trapero, de Frutos & Pedregal (2024), *Demand forecasting under lost sales stock policies*, International Journal of Forecasting 40(3), 1055–1068. [DOI](https://doi.org/10.1016/j.ijforecast.2023.09.004) | Shows that sales can understate demand during stockouts and proposes a Tobit Kalman Filter approach. | Pazora currently discloses censoring and does not claim to recover latent demand from production sales. It does not yet implement a censoring-aware estimator. |
| Integrated forecasting and inventory control | van der Haar, Wellens, Boute & Basten (2024), *Supervised learning for integrated forecasting and inventory control*, European Journal of Operational Research 319(2), 573–586. [DOI](https://doi.org/10.1016/j.ejor.2024.07.004) | Demonstrates direct learning of order quantities and integrated forecast/control objectives, including lost-sales and perishable settings. | Pazora uses a modular predict-then-plan architecture with a transparent rule-based calculator; it is not an end-to-end learned ordering policy. |
| Forecast accuracy versus inventory utility | Theodorou, Spiliotis & Assimakopoulos (2025), *Forecast accuracy and inventory performance: Insights on their relationship from the M5 competition data*, European Journal of Operational Research 322(2), 414–426. [DOI](https://doi.org/10.1016/j.ejor.2024.12.033) | Shows that lower forecast error does not necessarily imply better inventory performance; the relationship depends on demand patterns, policy parameters, and the relative costs of holding and lost sales. | Pazora's synthetic replay is a first policy-behavior check, not evidence that forecast improvements create lower cost or higher service in a retailer. Future evaluation must report both forecast metrics and operational outcomes. |
| Perishable grocery planning and waste prevention | Birkmaier, Imeri & Reiner (2024), *Improving supply chain planning for perishable food: data-driven implications for waste prevention*, Journal of Business Economics 94, 1–36. [DOI](https://doi.org/10.1007/s11573-024-01191-x) | Highlights perishability, demand sensing, collaboration, and operational performance measures as requirements for food-waste-oriented planning. | Pazora exposes FEFO expiry risk and cost exposure, but does not yet measure actual waste avoided or the causal effect of markdowns. |
| Stockout-annotated fresh-retail benchmark | Wang et al. (2025), *FreshRetailNet-50K: A Stockout-Annotated Censored Demand Dataset for Latent Demand Recovery and Forecasting in Fresh Retail*, arXiv:2505.16319. [arXiv](https://arxiv.org/abs/2505.16319) | Provides store-product sales with hourly stock-status annotations and supports research on latent-demand recovery. | It is a possible public benchmark for a later censoring-aware experiment. It is not a substitute for authorized local-store validation and should be labelled as an external benchmark. |
| Censored-demand and inventory pipeline evaluation | Azar (2026), *A Reproducible, Leakage-Free Pipeline for Censored Demand Forecasting and Inventory Optimization on FreshRetailNet-50K*, Inventions 11(5), 89. [DOI](https://doi.org/10.3390/inventions11050089) | Presents a recent end-to-end pipeline with censoring recovery, train-only feature construction, recursive forecasting, validation-based policy selection, and held-out inventory outcomes. | This is particularly close in scope to a forecast-to-order research pipeline. Pazora must distinguish itself by its marketplace-integrated, supplier-aware, lot/FEFO operational workflow and by transparent constraints—not by claiming novelty in leakage-free evaluation or forecast-to-order integration. |

## 3. What is standard in the current implementation

The following should be described as established methods or engineering adaptations:

- Seven-day moving-average demand baseline and last-observed-day / seasonal-naive comparisons.
- MAE and WAPE calculations on explicitly defined daily and evaluation-window observations.
- A normal-approximation safety-stock calculation using a selected z-score and lead-time scaling.
- Reorder-point logic based on lead-time demand and safety stock.
- MOQ and order-multiple rounding, inbound-purchase-order inclusion, and supplier-capacity shortfall reporting.
- FEFO lot sequencing and a margin-floor-derived maximum markdown ceiling.

These methods may be valuable in an integrated product, but their presence alone does not establish scientific novelty or optimality.

## 4. Defensible contribution statement

A conservative statement suitable for a technical paper or applied research report is:

> This work designs and implements a modular, auditable retail decision-support capability within an existing multi-vendor grocery marketplace. The system connects product-level sales-quality diagnostics and chronological multi-baseline forecast evaluation to advisory, supplier-aware replenishment planning and lot-level FEFO expiry-risk visibility. It explicitly separates observed retailer data, derived metrics, and synthetic policy experiments, and exposes the limitations caused by incomplete sales and historical availability records.

This is a **system/integration and reproducibility contribution**, not a claim of a new forecasting or inventory-control algorithm.

## 5. Evidence status and claims that are not yet supported

### Supported by the committed implementation and documented tests

- The backend exposes seller demand-backtest and advisory replenishment endpoints.
- The backtest uses chronological windows and compares the moving-average forecast with last-day and seasonal-naive baselines on matching product-day evaluations.
- The empirical residual interval is calibrated only from earlier completed evaluation windows and describes observed sales, not latent demand.
- The replenishment planner incorporates branch scope, current eligible lot stock, inbound accepted/partially received purchase orders, verified supplier offers, lead time, MOQ/order multiples, and supplier capacity.
- The synthetic replay compares explicitly synthetic replenishment policies on the same simulated demand sequence.
- The seller frontend contains replenishment and backtest panels; the committed mainline UI also displays daily baselines and observed-sales interval diagnostics.

### Not supported yet

- Forecast accuracy on an authorized real merchant dataset.
- Real historical stockout-censored or latent demand recovery.
- Achieved service level or fill rate in an actual store.
- Historical replenishment-policy superiority or reduced stockout costs.
- Actual food waste avoided, optimized markdown prices, or causal revenue/margin improvement.
- Generalization across Turkish independent grocery stores.

The Batman Sanal Market public catalog is a real observed catalog snapshot, not a transaction ledger or historical inventory feed. Any synthetic sales, stock, or latent demand generated from it must remain labelled synthetic.

## 6. Required next experiments for a stronger empirical paper

1. **Real-store evaluation:** obtain authorized, pseudonymized daily sales, availability transitions, lot/expiry, purchase-order and receipt data for one independent store (preferably 180–365 days; 90 days is exploratory only).
2. **Benchmark evaluation if local data are unavailable:** consider FreshRetailNet-50K as a separately labelled public benchmark, with its own protocol and limitations. Do not merge it with Batman catalog observations.
3. **Forecasting protocol:** use longer rolling training windows in addition to the current short 7-day baseline; compare models on identical product-day windows and report uncertainty and product-level demand intermittency.
4. **Censoring:** mark stockout-affected and unknown product-days separately. Do not convert missing sales rows or unknown availability into confirmed zero demand.
5. **Policy evaluation:** freeze policy parameters before the holdout period and compare no-replenishment, fixed-quantity, order-up-to, and Pazora's advisory rule on the same chronological history.
6. **Operational outcomes:** report fill rate, lost sales, stockout days, average inventory, holding/order/waste costs, supplier-capacity shortfall, and expiry exposure. Forecast MAE/WAPE alone is insufficient.
7. **Statistical uncertainty:** use paired comparisons on the same store-product-time units, report confidence intervals, and avoid selecting the best policy on the final test period.
8. **Markdown evaluation:** treat the current ceiling as a safety constraint only. Any claim of markdown optimization requires price-response evidence and a controlled or defensible quasi-experimental design.

## 7. Recommended paper framing

Until real-store or public stockout-annotated benchmark experiments are completed, frame the work as:

- an applied software architecture and reproducible synthetic policy study;
- a transparent decision-support prototype;
- a technical report describing implementation, synthetic sensitivity, and validation requirements.

Do not frame it as a validated demand-prediction model, optimal replenishment algorithm, proven food-waste reduction system, or a generalizable empirical study of Turkish retailers.

## References

1. Fildes, R., Ma, S., & Kolassa, S. (2022). Retail forecasting: Research and practice. *International Journal of Forecasting, 38*(4), 1283–1318. https://doi.org/10.1016/j.ijforecast.2019.06.004
2. Trapero, J. R., de Frutos, E. H., & Pedregal, D. J. (2024). Demand forecasting under lost sales stock policies. *International Journal of Forecasting, 40*(3), 1055–1068. https://doi.org/10.1016/j.ijforecast.2023.09.004
3. van der Haar, J. F., Wellens, A. P., Boute, R. N., & Basten, R. J. I. (2024). Supervised learning for integrated forecasting and inventory control. *European Journal of Operational Research, 319*(2), 573–586. https://doi.org/10.1016/j.ejor.2024.07.004
4. Theodorou, E., Spiliotis, E., & Assimakopoulos, V. (2025). Forecast accuracy and inventory performance: Insights on their relationship from the M5 competition data. *European Journal of Operational Research, 322*(2), 414–426. https://doi.org/10.1016/j.ejor.2024.12.033
5. Birkmaier, A., Imeri, A., & Reiner, G. (2024). Improving supply chain planning for perishable food: data-driven implications for waste prevention. *Journal of Business Economics, 94*, 1–36. https://doi.org/10.1007/s11573-024-01191-x
6. Wang, Y., et al. (2025). FreshRetailNet-50K: A Stockout-Annotated Censored Demand Dataset for Latent Demand Recovery and Forecasting in Fresh Retail. arXiv:2505.16319. https://arxiv.org/abs/2505.16319
7. Azar, J. (2026). A Reproducible, Leakage-Free Pipeline for Censored Demand Forecasting and Inventory Optimization on FreshRetailNet-50K. *Inventions, 11*(5), 89. https://doi.org/10.3390/inventions11050089
