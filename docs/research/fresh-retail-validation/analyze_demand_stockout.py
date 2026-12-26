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

FIELDS = [
    "rows",
    "stockout_rows",
    "stockout_hours",
    "sales_sum",
    "stockout_sales",
    "normal_sales",
    "normal_rows",
    "zero_sales",
    "negative_sales",
    "discount_sum",
    "discount_count"
]

def new_stats():
    return {field: 0.0 for field in FIELDS}

def update_stats(stats, sales, stockout, discount):
    n = len(sales)
    has_stockout = stockout > 0
    no_stockout = ~has_stockout

    stats["rows"] += n
    stats["stockout_rows"] += int(has_stockout.sum())
    stats["stockout_hours"] += int(stockout.sum())
    stats["sales_sum"] += float(sales.sum())
    stats["stockout_sales"] += float(sales[has_stockout].sum())
    stats["normal_sales"] += float(sales[no_stockout].sum())
    stats["normal_rows"] += int(no_stockout.sum())
    stats["zero_sales"] += int((sales == 0).sum())
    stats["negative_sales"] += int((sales < 0).sum())

    valid_discount = np.isfinite(discount)
    stats["discount_sum"] += float(discount[valid_discount].sum())
    stats["discount_count"] += int(valid_discount.sum())

def grouped_update(target, keys, sales, stockout, discount):
    unique_keys, inverse = np.unique(keys, return_inverse=True)

    for i, key in enumerate(unique_keys):
        mask = inverse == i

        if key not in target:
            target[key] = new_stats()

        update_stats(
            target[key],
            sales[mask],
            stockout[mask],
            discount[mask]
        )

def make_report(stats):
    rows = int(stats["rows"])
    stockout_rows = int(stats["stockout_rows"])
    normal_rows = int(stats["normal_rows"])

    return {
        "rows": rows,
        "stockout_rows": stockout_rows,
        "stockout_rate_percent": round(
            100 * stockout_rows / rows, 4
        ) if rows else 0,
        "normal_rows": normal_rows,
        "average_sales_all_days": round(
            stats["sales_sum"] / rows, 4
        ) if rows else 0,
        "average_sales_stockout_days": round(
            stats["stockout_sales"] / stockout_rows, 4
        ) if stockout_rows else None,
        "average_sales_normal_days": round(
            stats["normal_sales"] / normal_rows, 4
        ) if normal_rows else None,
        "zero_sales_days": int(stats["zero_sales"]),
        "zero_sales_rate_percent": round(
            100 * stats["zero_sales"] / rows, 4
        ) if rows else 0,
        "negative_sales_rows": int(stats["negative_sales"]),
        "average_stockout_hours_per_day": round(
            stats["stockout_hours"] / rows, 4
        ) if rows else 0,
        "average_discount": round(
            stats["discount_sum"] / stats["discount_count"], 4
        ) if stats["discount_count"] else None
    }

def export_groups(filename, groups):
    columns = [
        "id", "rows", "stockout_rows",
        "stockout_rate_percent",
        "normal_rows",
        "average_sales_all_days",
        "average_sales_stockout_days",
        "average_sales_normal_days",
        "zero_sales_days",
        "zero_sales_rate_percent",
        "negative_sales_rows",
        "average_stockout_hours_per_day",
        "average_discount"
    ]

    output = []

    for key, stats in groups.items():
        report = make_report(stats)
        report["id"] = int(key)
        output.append(report)

    output.sort(
        key=lambda x: x["stockout_rows"],
        reverse=True
    )

    with open(filename, "w", newline="", encoding="utf-8-sig") as f:
        writer = csv.DictWriter(f, fieldnames=columns)
        writer.writeheader()
        writer.writerows(output)

    return output

def analyze(name, path):
    pf = pq.ParquetFile(path)

    total = new_stats()
    products = {}
    categories = {}

    invalid = {
        "non_finite_sales": 0,
        "negative_sales": 0,
        "non_finite_discount": 0,
        "invalid_stockout_counter": 0
    }

    stockout_histogram = np.zeros(17, dtype=np.int64)

    for batch in pf.iter_batches(
        batch_size=250_000,
        columns=[
            "product_id",
            "first_category_id",
            "sale_amount",
            "stock_hour6_22_cnt",
            "discount"
        ]
    ):
        product = batch.column("product_id").to_numpy()
        category = batch.column("first_category_id").to_numpy()
        sales = batch.column("sale_amount").to_numpy()
        stockout = batch.column("stock_hour6_22_cnt").to_numpy()
        discount = batch.column("discount").to_numpy()

        invalid["non_finite_sales"] += int(
            (~np.isfinite(sales)).sum()
        )
        invalid["negative_sales"] += int(
            (sales < 0).sum()
        )
        invalid["non_finite_discount"] += int(
            (~np.isfinite(discount)).sum()
        )
        invalid["invalid_stockout_counter"] += int(
            ((stockout < 0) | (stockout > 16)).sum()
        )

        if not np.isfinite(sales).all():
            raise ValueError(f"Non-finite sales found in {name}")

        if ((stockout < 0) | (stockout > 16)).any():
            raise ValueError(f"Invalid stockout counter in {name}")

        stockout_histogram += np.bincount(
            stockout.astype(np.int64),
            minlength=17
        )

        update_stats(total, sales, stockout, discount)

        grouped_update(
            products, product, sales, stockout, discount
        )

        grouped_update(
            categories, category, sales, stockout, discount
        )

    product_rows = export_groups(
        f"{OUT}/product_analysis_{name}.csv",
        products
    )

    category_rows = export_groups(
        f"{OUT}/category_analysis_{name}.csv",
        categories
    )

    return {
        "dataset": name,
        "overall": make_report(total),
        "invalid_values": invalid,
        "stockout_hours_distribution": {
            str(i): int(v)
            for i, v in enumerate(stockout_histogram)
        },
        "top_10_products_by_stockout_days": product_rows[:10],
        "top_categories_by_stockout_days": category_rows[:20]
    }

results = {}

for name, path in FILES.items():
    print(f"Analyzing {name}...")
    results[name] = analyze(name, path)

output_file = f"{OUT}/DEMAND_STOCKOUT_ANALYSIS.json"

with open(output_file, "w", encoding="utf-8") as f:
    json.dump(results, f, indent=2, ensure_ascii=False)

print("\n========== DEMAND & STOCKOUT RESULTS ==========")

for name, result in results.items():
    print(f"\n=== {name.upper()} ===")
    print(json.dumps(result["overall"], indent=2))
    print("Invalid values:")
    print(json.dumps(result["invalid_values"], indent=2))

print("\nAnalysis files saved to:", OUT)
print("FINAL RESULT: SUCCESS")
