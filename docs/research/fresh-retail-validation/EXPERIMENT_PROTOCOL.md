# Experiment Protocol

## 1. Objective

Evaluate methods for recovering latent demand during stockout periods using FreshRetailNet-50K.

This is an external research validation. It is not a production deployment.

## 2. Unit of analysis

The published dataset contains store-product time series with hourly observations and stockout information.

The exact row schema, time representation, stock-status encoding, missing-value behavior, and aggregation semantics must be verified from the downloaded files before modeling.

## 3. Research tasks

### Task A: Data validation

- Verify source revision and file hashes.
- Inspect schema and data types.
- Count rows, stores, products, dates, and series.
- Check duplicate keys and temporal continuity.
- Validate stockout annotations and hourly sales arrays.
- Quantify missing and invalid values.

### Task B: Demand recovery

Compare at least:

1. Observed-sales baseline: treat recorded sales as demand.
2. A simple historical baseline using only information available before the prediction period.
3. A stockout-aware recovery method.

The exact methods and hyperparameters must be frozen before final evaluation.

### Task C: Evaluation

Use a chronological split. Do not randomly mix future observations into training data.

Report:
- WAPE.
- WPE (signed bias).
- MAE where meaningful.
- Results on stockout-affected observations.
- Results on non-stockout observations.
- Results by store/product groups where sample sizes permit.

Ground truth limitations must be stated explicitly. Naturally observed stockout periods do not reveal the complete unobserved demand. Controlled masking of non-stockout periods may provide an additional evaluation setting, but it is not equivalent to observing real latent demand during actual stockouts.

## 4. Leakage prevention

- Do not use future sales as historical features.
- Do not use future stock status to construct features available at prediction time.
- Fit transformations on training data only.
- Keep validation and final test periods chronological.
- Record all feature availability assumptions.

## 5. Reproducibility

Record:
- Dataset revision.
- SHA-256 hashes.
- Code commit.
- Runtime and package versions.
- Random seeds.
- Split boundaries.
- Model parameters.
- Evaluation commands.

## 6. Completion criteria

No result may be described as verified until:
- The dataset has passed integrity and quality checks.
- The evaluation split has been frozen.
- Baselines and candidate methods have run successfully.
- Metrics have been independently reproducible.
- Limitations and failed experiments have been documented.

## 7. Current status

Protocol documented. No dataset has been downloaded and no experiment has been run.
