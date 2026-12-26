# FreshRetailNet-50K — Data Quality Report

**Assessment date:** 2026-12-25
**Dataset revision:** `08c1fab7f9257bc73679d415d65d644165d351d4`
**Local data:** `research-data/external/FreshRetailNet-50K/`

## 1. Scope

This report documents the initial structural and consistency checks performed on the official FreshRetailNet-50K training and evaluation Parquet files.

The assessment covers:
- Row counts and date ranges.
- Distinct stores, products, and store-product series.
- Hourly list lengths.
- Stock-status values.
- Consistency between daily and hourly sales.
- Consistency between the daily stockout-hour counter and hourly stockout status.
- Negative daily sales and invalid stockout-hour counts.
- Top-level null counts reported by PyArrow.

This is an initial data-quality assessment, not a complete validation of every possible data issue.

## 2. Dataset-level results

| Metric | Train | Eval |
|---|---:|---:|
| Rows | 4,500,000 | 350,000 |
| Date range | 2024-03-28 to 2024-06-25 | 2024-06-26 to 2024-07-02 |
| Distinct stores | 898 | 898 |
| Distinct products | 865 | 865 |
| Distinct store-product pairs | 50,000 | 50,000 |
| `hours_sale` length | 24 for every row | 24 for every row |
| `hours_stock_status` length | 24 for every row | 24 for every row |

The evaluation period begins on the calendar day immediately following the training period.

## 3. Consistency checks

| Check | Train | Eval |
|---|---:|---:|
| Daily/hourly sales sum mismatches | 0 | 0 |
| Stockout-hour counter mismatches | 0 | 0 |
| Negative daily sales | 0 | 0 |
| Invalid `stock_hour6_22_cnt` values | 0 | 0 |
| Top-level null values across inspected columns | 0 | 0 |

For every row with a 24-element stock-status vector, the following equality held:

`stock_hour6_22_cnt == sum(hours_stock_status[6:22])`

The observed stock-status values were binary:

| Value | Train occurrences | Eval occurrences |
|---|---:|---:|
| 0 | 81,123,596 | 6,486,935 |
| 1 | 26,876,404 | 1,913,065 |

The stockout counter is bounded between 0 and 16, consistent with the 16 hourly positions in the interval represented by `[6:22]`.

Rows with at least one stockout hour:

| Metric | Train | Eval |
|---|---:|---:|
| Rows with `stock_hour6_22_cnt > 0` | 1,992,006 | 143,438 |
| Percentage of rows | 44.27% | 40.98% |

These percentages describe the observed dataset rows. They are not estimates of stockout prevalence across all retail stores or markets.

## 4. Interpretation

The files passed the initial structural and arithmetic consistency checks.

In particular:
- Both splits contain the expected 24 hourly entries per row.
- Daily sales match the sum of hourly sales in every inspected row.
- The daily stockout-hour counter matches the hourly status vector for every inspected row.
- No negative daily sales, invalid daily stockout-hour counts, or top-level nulls were reported.
- The training and evaluation date ranges are contiguous and non-overlapping at the dataset-wide level.

These results support proceeding to more detailed validation of the time-series structure.

## 5. Checks still pending

The following checks have not yet been completed and must not be assumed to have passed:

1. Duplicate `(store_id, product_id, dt)` keys.
2. Exactly 90 training dates and 7 evaluation dates for every store-product series.
3. Missing dates or irregular time-series coverage within individual series.
4. Null elements inside nested hourly lists.
5. Negative or non-finite hourly sales values.
6. Category and hierarchy consistency across product and store identifiers.
7. Any further domain-specific anomalies relevant to stockout-censored demand estimation.

## 6. Research boundary

This assessment concerns the external FreshRetailNet-50K dataset only.

It does not validate:
- Pazora production data.
- Turkish merchant demand patterns.
- Supplier lead times or minimum order quantities.
- Expiry, FEFO, or markdown decisions.
- The complete Pazora replenishment engine.
- Commercial performance or business impact.

No production backend, API, database, or model was changed as part of this assessment.

## 7. Reproducibility

The assessment was performed by streaming the Parquet files in batches using PyArrow. The checks were run separately against `train.parquet` and `eval.parquet`.

Raw dataset files remain local research artifacts under the Git-ignored `research-data/` directory and should not be committed to the repository.

## 8. Sources

- Official dataset: https://huggingface.co/datasets/Dingdong-Inc/FreshRetailNet-50K
- Research paper: https://arxiv.org/abs/2505.16319
- Official baseline repository: https://github.com/Dingdong-Inc/frn-50k-baseline

## 9. Store-Product Series Validation

A second validation stage checked the daily time-series keys and coverage.

| Check | Train | Eval |
|---|---:|---:|
| Distinct store-product series | 50,000 | 50,000 |
| Duplicate `(store_id, product_id, dt)` keys | 0 | 0 |
| Series with expected row count | 50,000 | 50,000 |
| Series with incorrect row count | 0 | 0 |
| Series with incorrect date range | 0 | 0 |
| Series failing validation | 0 | 0 |

Expected coverage:
- Train: 90 consecutive calendar days, 2024-03-28 to 2024-06-25.
- Eval: 7 consecutive calendar days, 2024-06-26 to 2024-07-02.

## 10. Train-Eval Series Identity

The store-product pair sets were compared directly.

| Check | Result |
|---|---:|
| Train series | 50,000 |
| Eval series | 50,000 |
| Series only in Train | 0 |
| Series only in Eval | 0 |
| Identical series sets | Yes |

Therefore, both splits contain exactly the same store-product series.

This supports a temporal evaluation design on previously observed series. It does not establish generalization to unseen stores or products.

## 11. Updated Validation Conclusion

The following have passed:
- Dataset-level structural checks.
- Daily/hourly sales arithmetic consistency.
- Hourly stockout counter consistency.
- Daily key uniqueness.
- Per-series daily coverage.
- Train-Eval store-product identity.

Remaining limitations include:
- Null values inside nested hourly lists have not been independently checked.
- Hourly sales finiteness and non-negativity have not been independently checked.
- Demand censoring during stockouts remains a research concern.
- This external dataset does not validate Pazora production data or commercial performance.

The dataset is approved for the next exploratory research stage, subject to the limitations above.
