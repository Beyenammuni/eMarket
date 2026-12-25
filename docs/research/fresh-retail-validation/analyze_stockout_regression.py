
from pathlib import Path
import warnings

import numpy as np
import pandas as pd
import statsmodels.formula.api as smf

ROOT = Path(__file__).resolve().parents[3]

DATA_DIR = ROOT / "research-data" / "external" / "FreshRetailNet-50K"
OUTPUT_DIR = (
    ROOT
    / "docs"
    / "research"
    / "fresh-retail-validation"
    / "analysis"
)

OUTPUT_DIR.mkdir(parents=True, exist_ok=True)

PRODUCTS = [267, 4]

COLUMNS = [
    "store_id",
    "product_id",
    "dt",
    "sale_amount",
    "stock_hour6_22_cnt",
    "discount",
    "holiday_flag",
    "activity_flag",
    "precpt",
    "avg_temperature",
    "avg_humidity",
    "avg_wind_level",
]

CONTROLS = [
    "discount",
    "holiday_flag",
    "activity_flag",
    "precpt",
    "avg_temperature",
    "avg_humidity",
    "avg_wind_level",
]


def load_product_data(file_path, product_id):
    df = pd.read_parquet(
        file_path,
        columns=COLUMNS,
        filters=[("product_id", "==", product_id)],
    )

    df["dt"] = pd.to_datetime(df["dt"], errors="coerce")

    numeric_columns = [
        "sale_amount",
        "stock_hour6_22_cnt",
        *CONTROLS,
    ]

    for column in numeric_columns:
        df[column] = pd.to_numeric(
            df[column], errors="coerce"
        )

    df = df.replace([np.inf, -np.inf], np.nan)
    df = df.dropna(subset=COLUMNS)

    df["stockout_bin"] = pd.cut(
        df["stock_hour6_22_cnt"],
        bins=[-1, 0, 4, 8, 12, 16],
        labels=["0h", "1-4h", "5-8h", "9-12h", "13-16h"],
    )

    return df


def fit_model(df, formula, model_name):
    model = smf.ols(
        formula=formula,
        data=df,
    ).fit(
        cov_type="cluster",
        cov_kwds={"groups": df["store_id"]},
    )

    rows = []
    confidence_intervals = model.conf_int()

    for term in model.params.index:
        rows.append({
            "model": model_name,
            "term": term,
            "coefficient": model.params[term],
            "std_error": model.bse[term],
            "p_value": model.pvalues[term],
            "ci_lower": confidence_intervals.loc[term, 0],
            "ci_upper": confidence_intervals.loc[term, 1],
        })

    return model, rows


def run_analysis(dataset_name, file_path, product_id):
    print(f"\n{'=' * 65}")
    print(f"{dataset_name.upper()} | PRODUCT {product_id}")
    print("=" * 65)

    df = load_product_data(file_path, product_id)

    print("Rows:", len(df))
    print("Stores:", df["store_id"].nunique())
    print("Dates:", df["dt"].nunique())

    if len(df) == 0:
        print("SKIPPED: no valid rows")
        return []

    print("\nStockout hours distribution:")
    print(df["stock_hour6_22_cnt"].value_counts().sort_index())

    results = []

    formula_linear = (
        "sale_amount ~ stock_hour6_22_cnt + "
        + " + ".join(CONTROLS)
        + " + C(store_id) + C(dt)"
    )

    formula_categorical = (
        "sale_amount ~ C(stockout_bin, Treatment(reference='0h')) + "
        + " + ".join(CONTROLS)
        + " + C(store_id) + C(dt)"
    )

    for name, formula in [
        ("linear_hours", formula_linear),
        ("categorical_hours", formula_categorical),
    ]:
        try:
            with warnings.catch_warnings():
                warnings.simplefilter("ignore")

                model, model_rows = fit_model(
                    df,
                    formula,
                    name,
                )

            for row in model_rows:
                row["dataset"] = dataset_name
                row["product_id"] = product_id
                row["observations"] = int(model.nobs)
                row["stores"] = df["store_id"].nunique()
                row["dates"] = df["dt"].nunique()
                row["r_squared"] = model.rsquared
                row["adjusted_r_squared"] = model.rsquared_adj

            results.extend(model_rows)

            print(f"\n{name}")
            print("R-squared:", round(model.rsquared, 5))
            print("Adjusted R-squared:", round(model.rsquared_adj, 5))
            print("Observations:", int(model.nobs))
            print("Clusters:", df["store_id"].nunique())

            if name == "linear_hours":
                print(
                    "Stockout-hours coefficient:",
                    model.params.get("stock_hour6_22_cnt"),
                )
                print(
                    "P-value:",
                    model.pvalues.get("stock_hour6_22_cnt"),
                )

            if name == "categorical_hours":
                print("\nCategorical stockout coefficients:")

                for term in model.params.index:
                    if "stockout_bin" in term:
                        ci = model.conf_int().loc[term]

                        print(
                            term,
                            "| coefficient:",
                            round(model.params[term], 6),
                            "| p-value:",
                            model.pvalues[term],
                            "| CI:",
                            tuple(ci.round(6)),
                        )

        except Exception as exc:
            print(f"MODEL ERROR ({name}): {exc}")

    return results


def main():
    all_results = []

    datasets = {
        "train": DATA_DIR / "train.parquet",
        "eval": DATA_DIR / "eval.parquet",
    }

    for dataset_name, file_path in datasets.items():
        if not file_path.exists():
            raise FileNotFoundError(file_path)

        for product_id in PRODUCTS:
            all_results.extend(
                run_analysis(
                    dataset_name,
                    file_path,
                    product_id,
                )
            )

    output = pd.DataFrame(all_results)

    output_path = OUTPUT_DIR / "STOCKOUT_REGRESSION_RESULTS.csv"
    output.to_csv(output_path, index=False)

    print("\n" + "=" * 65)
    print("ANALYSIS COMPLETE")
    print("Results:", output_path)
    print("Coefficient rows:", len(output))
    print("=" * 65)


if __name__ == "__main__":
    main()
