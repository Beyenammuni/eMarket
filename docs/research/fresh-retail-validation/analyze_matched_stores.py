
import csv
import math
import statistics
from collections import defaultdict
from pathlib import Path

import pyarrow.parquet as pq


DATA_DIR = Path("research-data/external/FreshRetailNet-50K")
OUTPUT_DIR = Path("docs/research/fresh-retail-validation/analysis")

PRODUCTS = [267, 4]

BINS = {
    0: "0 hours",
    1: "1-4 hours",
    2: "5-8 hours",
    3: "9-12 hours",
    4: "13-16 hours",
}


def get_bin(hours):
    if hours == 0:
        return 0
    if 1 <= hours <= 4:
        return 1
    if 5 <= hours <= 8:
        return 2
    if 9 <= hours <= 12:
        return 3
    if 13 <= hours <= 16:
        return 4
    return None


def analyze_dataset(dataset_name):
    parquet_path = DATA_DIR / f"{dataset_name}.parquet"

    if not parquet_path.exists():
        raise FileNotFoundError(parquet_path)

    print(f"\nReading {parquet_path} ...")

    parquet_file = pq.ParquetFile(parquet_path)

    # (product_id, store_id, bin_id) -> [count, sum_sales]
    aggregates = defaultdict(lambda: [0, 0.0])

    for batch in parquet_file.iter_batches(
        batch_size=100_000,
        columns=[
            "store_id",
            "product_id",
            "sale_amount",
            "stock_hour6_22_cnt",
        ],
    ):
        data = batch.to_pydict()

        for store_id, product_id, sales, hours in zip(
            data["store_id"],
            data["product_id"],
            data["sale_amount"],
            data["stock_hour6_22_cnt"],
        ):
            if product_id not in PRODUCTS:
                continue

            if sales is None or hours is None:
                continue

            sales = float(sales)
            hours = int(hours)

            if not math.isfinite(sales):
                continue

            bin_id = get_bin(hours)

            if bin_id is None:
                continue

            key = (int(product_id), int(store_id), bin_id)
            aggregates[key][0] += 1
            aggregates[key][1] += sales

    # Organize data by product and store.
    per_store = defaultdict(dict)

    for key, values in aggregates.items():
        product_id, store_id, bin_id = key
        count, total_sales = values

        per_store[(product_id, store_id)][bin_id] = {
            "days": count,
            "mean_sales": total_sales / count,
        }

    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)

    # Save per-store observations.
    store_file = OUTPUT_DIR / (
        f"within_store_hours_by_store_{dataset_name}.csv"
    )

    with store_file.open(
        "w", newline="", encoding="utf-8-sig"
    ) as file:
        writer = csv.DictWriter(
            file,
            fieldnames=[
                "product_id",
                "store_id",
                "stockout_bin",
                "stockout_bin_label",
                "days",
                "mean_sales",
            ],
        )
        writer.writeheader()

        for (product_id, store_id), bins in sorted(per_store.items()):
            for bin_id, values in sorted(bins.items()):
                writer.writerow({
                    "product_id": product_id,
                    "store_id": store_id,
                    "stockout_bin": bin_id,
                    "stockout_bin_label": BINS[bin_id],
                    "days": values["days"],
                    "mean_sales": round(values["mean_sales"], 6),
                })

    results = []

    print(f"\n========== {dataset_name.upper()} ==========")

    # Train has 90 days; Eval has only 7 days.
    minimum_days = 5 if dataset_name == "train" else 2

    for product_id in PRODUCTS:
        print(f"\n--- Product {product_id} ---")

        for bin_id in range(1, 5):
            differences = []
            relative_differences = []

            lower = 0
            higher = 0
            equal = 0

            for (current_product, store_id), bins in per_store.items():
                if current_product != product_id:
                    continue

                baseline = bins.get(0)
                comparison = bins.get(bin_id)

                if baseline is None or comparison is None:
                    continue

                if baseline["days"] < minimum_days:
                    continue

                if comparison["days"] < minimum_days:
                    continue

                baseline_sales = baseline["mean_sales"]
                comparison_sales = comparison["mean_sales"]

                difference = comparison_sales - baseline_sales
                differences.append(difference)

                if difference < 0:
                    lower += 1
                elif difference > 0:
                    higher += 1
                else:
                    equal += 1

                if baseline_sales != 0:
                    relative = (
                        difference / abs(baseline_sales)
                    ) * 100
                    relative_differences.append(relative)

            matched = len(differences)

            result = {
                "dataset": dataset_name,
                "product_id": product_id,
                "comparison": f"{BINS[bin_id]} vs 0 hours",
                "minimum_days_per_condition": minimum_days,
                "matched_stores": matched,
                "mean_sales_difference": (
                    round(statistics.mean(differences), 6)
                    if matched else None
                ),
                "median_sales_difference": (
                    round(statistics.median(differences), 6)
                    if matched else None
                ),
                "stores_with_lower_sales": lower,
                "stores_with_higher_sales": higher,
                "stores_with_equal_sales": equal,
                "median_relative_difference_percent": (
                    round(statistics.median(relative_differences), 4)
                    if relative_differences else None
                ),
                "relative_difference_stores": len(relative_differences),
            }

            results.append(result)
            print(result)

    summary_file = OUTPUT_DIR / (
        f"matched_stores_summary_{dataset_name}.csv"
    )

    with summary_file.open(
        "w", newline="", encoding="utf-8-sig"
    ) as file:
        writer = csv.DictWriter(
            file,
            fieldnames=list(results[0].keys()),
        )
        writer.writeheader()
        writer.writerows(results)

    print(f"\nPer-store data saved: {store_file}")
    print(f"Summary saved: {summary_file}")

    return results


def main():
    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)

    all_results = []

    for dataset_name in ["train", "eval"]:
        results = analyze_dataset(dataset_name)
        all_results.extend(results)

    combined_file = OUTPUT_DIR / "matched_stores_summary_all.csv"

    with combined_file.open(
        "w", newline="", encoding="utf-8-sig"
    ) as file:
        writer = csv.DictWriter(
            file,
            fieldnames=list(all_results[0].keys()),
        )
        writer.writeheader()
        writer.writerows(all_results)

    print("\n========================================")
    print("FINAL RESULT: SUCCESS")
    print(f"Combined summary: {combined_file}")
    print("========================================")


if __name__ == "__main__":
    main()
