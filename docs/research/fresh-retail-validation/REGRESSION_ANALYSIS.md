\# Stockout and Sales Regression Analysis



\## 1. Purpose



This analysis examines the statistical association between daily stockout hours and daily sales for two selected products (267 and 4) in the FreshRetailNet-50K dataset.



The objective is to understand whether the relationship is consistent across products and whether it remains visible after controlling for observed factors and stable store-level and date-level differences.



This is an exploratory statistical analysis. It does not establish causality or validate the Pazora production engine.



\## 2. Dataset and evaluation periods



| Dataset | Period | Rows in original dataset |

|---|---|---:|

| Train | 2024-03-28 to 2024-06-25 | 4,500,000 |

| Eval | 2024-06-26 to 2024-07-02 | 350,000 |



The evaluation period contains only seven days. Both periods contain the same 50,000 store-product series.



The regression uses only records for the selected product and the required model variables.



\## 3. Methodology



Two OLS specifications were fitted separately for each product and dataset.



\### Linear specification



```text

sale\_amount \~ stock\_hour6\_22\_cnt

&#x20;           + discount

&#x20;           + holiday\_flag

&#x20;           + activity\_flag

&#x20;           + precpt

&#x20;           + avg\_temperature

&#x20;           + avg\_humidity

&#x20;           + avg\_wind\_level

&#x20;           + C(store\_id)

&#x20;           + C(dt)

```



\### Categorical specification



Stockout hours were grouped into five categories:



\- 0h (reference category)

\- 1–4h

\- 5–8h

\- 9–12h

\- 13–16h



The same observed controls, store fixed effects, and date fixed effects were included.



Standard errors were clustered by store.



The coefficients represent differences in `sale\_amount` units relative to the reference category, conditional on the model's included variables.



\## 4. Sample sizes and stockout-category support



| Product | Dataset | Observations | Stores | Dates |

|---|---|---:|---:|---:|

| 267 | Train | 11,790 | 131 | 90 |

| 267 | Eval | 917 | 131 | 7 |

| 4 | Train | 70,470 | 783 | 90 |

| 4 | Eval | 5,481 | 783 | 7 |



\### Category counts



| Product | Dataset | 0h | 1–4h | 5–8h | 9–12h | 13–16h |

|---|---|---:|---:|---:|---:|---:|

| 267 | Train | 2,578 | 3,096 | 2,340 | 1,360 | 2,416 |

| 267 | Eval | 714 | 147 | 43 | 12 | 1 |

| 4 | Train | 36,632 | 11,505 | 14,106 | 5,982 | 2,245 |

| 4 | Eval | 2,967 | 703 | 1,007 | 406 | 398 |



The upper stockout categories for Product 267 in Eval have very limited support. In particular, the 13–16h category contains only one observation.



\## 5. Categorical regression results



Coefficients below are relative to the 0h reference category.



\### Product 267 — Train



| Category | Coefficient | 95% confidence interval | p-value |

|---|---:|---:|---:|

| 1–4h | -1.373865 | \[-1.624858, -1.122872] | 7.50e-27 |

| 5–8h | -4.515858 | \[-4.999904, -4.031813] | 1.08e-74 |

| 9–12h | -9.877687 | \[-10.628189, -9.127184] | 9.85e-147 |

| 13–16h | -14.378826 | \[-15.255128, -13.502524] | 6.38e-227 |



The estimated association is increasingly negative as stockout hours increase.



\### Product 267 — Eval



| Category | Coefficient | 95% confidence interval | p-value |

|---|---:|---:|---:|

| 1–4h | -1.201903 | \[-1.822036, -0.581769] | 0.000145 |

| 5–8h | -5.639649 | \[-7.055925, -4.223374] | 5.97e-15 |

| 9–12h | -16.376224 | \[-19.151601, -13.600847] | 6.21e-31 |

| 13–16h | -23.322742 | \[-24.283831, -22.361653] | printed as 0.0 |



\*\*Critical limitation:\*\* the 9–12h category has only 12 observations and the 13–16h category has only one. These estimates must not be treated as reliable evidence of a general relationship. Their apparently small p-values do not overcome the lack of data support.



\### Product 4 — Train



| Category | Coefficient | 95% confidence interval | p-value |

|---|---:|---:|---:|

| 1–4h | +0.402501 | \[+0.372679, +0.432322] | 3.34e-154 |

| 5–8h | +0.049999 | \[+0.018413, +0.081584] | 0.001919 |

| 9–12h | -0.233729 | \[-0.292892, -0.174567] | 9.70e-15 |

| 13–16h | -0.427525 | \[-0.531671, -0.323379] | 8.57e-16 |



The relationship is nonlinear: the first two categories are positive relative to the reference category, while the higher stockout categories are negative.



\### Product 4 — Eval



| Category | Coefficient | 95% confidence interval | p-value |

|---|---:|---:|---:|

| 1–4h | +0.243510 | \[+0.192098, +0.294921] | 1.64e-20 |

| 5–8h | +0.096442 | \[+0.056114, +0.136770] | 2.77e-06 |

| 9–12h | -0.127432 | \[-0.192507, -0.062356] | 0.000124 |

| 13–16h | -0.506459 | \[-0.579711, -0.433208] | 7.80e-42 |



The direction of the nonlinear pattern is similar to Train, and the category counts are substantially larger than those for Product 267 in Eval.



\## 6. Linear model results



| Product | Dataset | Stockout-hour coefficient | p-value | R² |

|---|---|---:|---:|---:|

| 267 | Train | -1.176615 | 4.16e-234 | 0.94532 |

| 267 | Eval | -1.288831 | 1.22e-37 | 0.88663 |

| 4 | Train | -0.022464 | 7.53e-21 | 0.76843 |

| 4 | Eval | -0.023223 | 1.88e-30 | 0.66659 |



The linear specification summarizes an average slope. For Product 4, the categorical specification reveals a nonlinear pattern that a single linear coefficient does not adequately describe.



The reported R² values include store and date fixed effects. They are not out-of-sample forecasting scores and must not be interpreted as evidence of forecasting accuracy.



\## 7. Interpretation



\### Product 267



The Train results show a strong negative conditional association between stockout hours and daily sales. The direction of the first Eval category is consistent with Train.



However, the higher Eval categories are too sparsely populated to support reliable conclusions. The apparent gradient across all Eval categories should therefore not be presented as robust validation.



\### Product 4



Both Train and Eval show a similar nonlinear pattern:



\- 1–4h: positive association relative to 0h.

\- 5–8h: positive association, smaller than the first category.

\- 9–12h: negative association.

\- 13–16h: more negative association.



This is a product-specific pattern, not evidence that the same relationship applies to all products.



\## 8. Limitations



1\. \*\*No causal identification:\*\* daily sales and stockout hours are jointly determined. Strong demand can cause stockouts, while stockouts can also restrict sales opportunities.

2\. \*\*Same-day aggregation:\*\* daily totals do not establish whether stockouts preceded or followed the observed sales.

3\. \*\*Unobserved confounding:\*\* the model does not fully control for product-specific demand changes, promotions, replenishment decisions, or all local events.

4\. \*\*Short Eval period:\*\* seven dates provide limited temporal validation and weaken the reliability of generalization claims.

5\. \*\*Sparse categories:\*\* Product 267's upper Eval categories have only 12 and 1 observations.

6\. \*\*Unverified variable semantics:\*\* the exact meaning and scale of `discount` have not yet been confirmed from authoritative dataset documentation.

7\. \*\*Unconfirmed target units:\*\* the unit represented by `sale\_amount` has not yet been independently verified. Coefficients are therefore reported in `sale\_amount` units.

8\. \*\*P-value underflow:\*\* the displayed p-value of 0.0 is a numerical representation limit, not a mathematically exact zero.

9\. \*\*Fixed-effect interpretation:\*\* high R² values partly reflect store and date indicators and do not establish predictive performance.

10\. \*\*External validity:\*\* the analysis uses a public dataset and does not validate Pazora's production data, inventory records, expiry dates, supplier lead times, or business outcomes.



\## 9. Conclusion



The analysis identifies product-specific associations between stockout duration and daily sales.



Product 267 exhibits a negative conditional association in Train, with limited directional support in Eval. Product 4 exhibits a nonlinear pattern that is broadly similar across the two periods.



These results justify further investigation into demand forecasting and inventory decision methods. They do not establish that stockouts cause the observed sales differences, and they do not demonstrate that the Pazora engine is production-ready.



The next research stage should evaluate forecasting performance separately using time-respecting validation and simple baselines. The seven-day Eval period should be treated as a limited external check, not as the sole basis for model selection.
