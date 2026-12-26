import os
import csv
import numpy as np
import pyarrow.parquet as pq

BASE = "research-data/external/FreshRetailNet-50K"
OUT = "docs/research/fresh-retail-validation/analysis"

PRODUCTS = {267, 4}
BINS = [
    ("0 hours", 0, 0),
    ("1-4 hours", 1, 4),
    ("5-8 hours", 5, 8),
    ("9-12 hours", 9, 12),
    ("13-16 hours", 13, 16),
]
MIN_ROWS = 5

for dataset in ["train", "eval"]:
    path = os.path.join(BASE, f"{dataset}.parquet")
    aggregates = {}

    pf = pq.ParquetFile(path)

    for batch in pf.iter_batches(
        batch_size=250000,
        columns=[
            "store_id",
            "product_id",
            "sale_amount",
            "stock_hour6_22_cnt",
            "discount"
        ]
    ):
        data = batch.to_pydict()

        for i, product in enumerate(data["product_id"]):
            if product not in PRODUCTS:
                continue

            hours = int(data["stock_hour6_22_cnt"][i])
            sale = float(data["sale_amount"][i])
            discount = float(data["discount"][i])
            store = int(data["store_id"][i])

            if not np.isfinite(sale) or not np.isfinite(discount):
                continue

            bin_index = next(
                j for j, (_, low, high) in enumerate(BINS)
                if low <= hours <= high
            )

            key = (product, store, bin_index)

            if key not in aggregates:
                aggregates[key] = [0, 0.0, 0.0]

            item = aggregates[key]
            item[0] += 1
            item[1] += sale
            item[2] += discount

    output_rows = []

    print(f"\n========== {dataset.upper()} ==========")

    for product in sorted(PRODUCTS):
        print(f"\n--- Product {product} ---")

        for bin_index, (label, _, _) in enumerate(BINS):
            store_sales = []
            store_discounts = []
            total_rows = 0

            for (p, store, b), values in aggregates.items():
                if p != product or b != bin_index:
                    continue

                count, sales_sum, discount_sum = values

                if count < MIN_ROWS:
                    continue

                store_sales.append(sales_sum / count)
                store_discounts.append(discount_sum / count)
                total_rows += count

            if not store_sales:
                result = {
                    "dataset": dataset,
                    "product_id": product,
                    "hours_bin": label,
                    "stores": 0,
                    "daily_rows": 0,
                    "macro_mean_sales": None,
                    "median_store_sales": None,
                    "macro_mean_discount": None
                }
            else:
                result = {
                    "dataset": dataset,
                    "product_id": product,
                    "hours_bin": label,
                    "stores": len(store_sales),
                    "daily_rows": total_rows,
                    "macro_mean_sales": round(
                        float(np.mean(store_sales)), 6
                    ),
                    "median_store_sales": round(
                        float(np.median(store_sales)), 6
                    ),
                    "macro_mean_discount": round(
                        float(np.mean(store_discounts)), 6
                    )
                }

            output_rows.append(result)

            print(
                f"{label:<16} "
                f"stores={result['stores']:>4} "
                f"rows={result['daily_rows']:>7} "
                f"macro_sales={result['macro_mean_sales']} "
                f"median_store_sales={result['median_store_sales']} "
                f"macro_discount={result['macro_mean_discount']}"
            )

    output_path = os.path.join(
        OUT, f"within_store_hours_{dataset}.csv"
    )

    with open(output_path, "w", encoding="utf-8-sig", newline="") as f:
        writer = csv.DictWriter(
            f,
            fieldnames=list(output_rows[0].keys())
        )
        writer.writeheader()
        writer.writerows(output_rows)

print("\nFINAL RESULT: SUCCESS")
