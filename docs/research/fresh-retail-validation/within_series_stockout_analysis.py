import os
import json
import csv
import numpy as np
import pyarrow.parquet as pq

BASE = "research-data/external/FreshRetailNet-50K"
OUT = "docs/research/fresh-retail-validation/analysis"

os.makedirs(OUT, exist_ok=True)

FILES = {
    "train": f"{BASE}/train.parquet",
    "eval": f"{BASE}/eval.parquet"
}

def analyze(name, path):
    pf = pq.ParquetFile(path)
    series = {}

    for batch in pf.iter_batches(
        batch_size=250_000,
        columns=[
            "store_id",
            "product_id",
            "sale_amount",
            "stock_hour6_22_cnt"
        ]
    ):
        stores = batch.column("store_id").to_numpy()
        products = batch.column("product_id").to_numpy()
        sales = batch.column("sale_amount").to_numpy()
        stockout = batch.column("stock_hour6_22_cnt").to_numpy()

        pairs = np.column_stack((stores, products))
        unique_pairs, inverse = np.unique(
            pairs, axis=0, return_inverse=True
        )

        has_stockout = stockout > 0
        normal = ~has_stockout

        size = len(unique_pairs)

        total_count = np.bincount(inverse, minlength=size)
        stockout_count = np.bincount(
            inverse, weights=has_stockout.astype(np.int64),
            minlength=size
        )
        normal_count = np.bincount(
            inverse, weights=normal.astype(np.int64),
            minlength=size
        )

        stockout_sales = np.bincount(
            inverse,
            weights=np.where(has_stockout, sales, 0.0),
            minlength=size
        )

        normal_sales = np.bincount(
            inverse,
            weights=np.where(normal, sales, 0.0),
            minlength=size
        )

        for i, pair in enumerate(unique_pairs):
            key = (int(pair[0]), int(pair[1]))

            if key not in series:
                series[key] = [0, 0, 0, 0.0, 0.0]

            item = series[key]
            item[0] += int(total_count[i])
            item[1] += int(stockout_count[i])
            item[2] += int(normal_count[i])
            item[3] += float(stockout_sales[i])
            item[4] += float(normal_sales[i])

    rows = []
    for (store, product), values in series.items():
        total, stock_days, normal_days, stock_sales, normal_sales = values

        if stock_days == 0 or normal_days == 0:
            continue

        stock_mean = stock_sales / stock_days
        normal_mean = normal_sales / normal_days
        difference = stock_mean - normal_mean

        relative = (
            100 * difference / normal_mean
            if normal_mean != 0 else None
        )

        rows.append({
            "store_id": store,
            "product_id": product,
            "total_days": total,
            "stockout_days": stock_days,
            "normal_days": normal_days,
            "stockout_mean_sales": stock_mean,
            "normal_mean_sales": normal_mean,
            "sales_difference": difference,
            "relative_difference_percent": relative
        })

    if not rows:
        raise ValueError("No series contain both conditions.")

    differences = np.array([
        r["sales_difference"] for r in rows
    ])

    relative = np.array([
        r["relative_difference_percent"]
        for r in rows
        if r["relative_difference_percent"] is not None
    ])

    summary = {
        "dataset": name,
        "total_series": len(series),
        "series_with_both_conditions": len(rows),
        "series_with_lower_sales_during_stockout": int(
            np.sum(differences < 0)
        ),
        "series_with_higher_sales_during_stockout": int(
            np.sum(differences > 0)
        ),
        "series_with_equal_sales": int(
            np.sum(differences == 0)
        ),
        "percentage_lower_sales": round(
            100 * np.mean(differences < 0), 4
        ),
        "mean_within_series_sales_difference": round(
            float(np.mean(differences)), 6
        ),
        "median_within_series_sales_difference": round(
            float(np.median(differences)), 6
        ),
        "mean_relative_difference_percent": round(
            float(np.mean(relative)), 4
        ) if len(relative) else None,
        "median_relative_difference_percent": round(
            float(np.median(relative)), 4
        ) if len(relative) else None
    }

    output = f"{OUT}/within_series_{name}.csv"

    with open(output, "w", newline="", encoding="utf-8-sig") as f:
        writer = csv.DictWriter(f, fieldnames=list(rows[0].keys()))
        writer.writeheader()
        writer.writerows(rows)

    return summary

results = {}

for name, path in FILES.items():
    print(f"Analyzing {name}...")
    results[name] = analyze(name, path)

output = f"{OUT}/WITHIN_SERIES_STOCKOUT_ANALYSIS.json"

with open(output, "w", encoding="utf-8") as f:
    json.dump(results, f, indent=2, ensure_ascii=False)

print("\n========== WITHIN-SERIES RESULTS ==========")

for name, result in results.items():
    print(f"\n=== {name.upper()} ===")
    print(json.dumps(result, indent=2))

print("\nSaved:", output)
print("FINAL RESULT: SUCCESS")
