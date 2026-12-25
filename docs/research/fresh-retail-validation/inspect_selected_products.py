import csv
import os
import numpy as np

BASE = "docs/research/fresh-retail-validation/analysis"
TARGETS = [267, 4]

for dataset in ["train", "eval"]:
    path = os.path.join(BASE, f"within_series_{dataset}.csv")

    rows = []
    with open(path, "r", encoding="utf-8-sig", newline="") as f:
        for r in csv.DictReader(f):
            if int(r["product_id"]) in TARGETS:
                rows.append({
                    "store_id": int(r["store_id"]),
                    "product_id": int(r["product_id"]),
                    "stockout_days": int(r["stockout_days"]),
                    "normal_days": int(r["normal_days"]),
                    "stockout_mean": float(r["stockout_mean_sales"]),
                    "normal_mean": float(r["normal_mean_sales"]),
                    "difference": float(r["sales_difference"])
                })

    print(f"\n========== {dataset.upper()} ==========")

    for product in TARGETS:
        selected = [r for r in rows if r["product_id"] == product]

        if not selected:
            print(f"\nProduct {product}: no eligible series")
            continue

        diffs = np.array([r["difference"] for r in selected])

        print(f"\nProduct {product}")
        print("Series:", len(selected))
        print("Negative:", int(np.sum(diffs < 0)))
        print("Positive:", int(np.sum(diffs > 0)))
        print("Mean difference:", round(float(np.mean(diffs)), 6))
        print("Median difference:", round(float(np.median(diffs)), 6))
        print("P5:", round(float(np.percentile(diffs, 5)), 6))
        print("P95:", round(float(np.percentile(diffs, 95)), 6))

        print("Most negative 3:")
        for r in sorted(selected, key=lambda x: x["difference"])[:3]:
            print(r)

        print("Most positive 3:")
        for r in sorted(selected, key=lambda x: x["difference"], reverse=True)[:3]:
            print(r)

print("\nFINAL RESULT: SUCCESS")
