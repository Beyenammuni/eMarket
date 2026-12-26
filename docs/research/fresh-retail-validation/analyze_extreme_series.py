import csv
import json
import os
import numpy as np

BASE = "docs/research/fresh-retail-validation/analysis"
DATASETS = ["train", "eval"]

def load_rows(name):
    path = os.path.join(BASE, f"within_series_{name}.csv")
    rows = []

    with open(path, "r", encoding="utf-8-sig", newline="") as f:
        for row in csv.DictReader(f):
            row["store_id"] = int(row["store_id"])
            row["product_id"] = int(row["product_id"])
            row["stockout_days"] = int(row["stockout_days"])
            row["normal_days"] = int(row["normal_days"])
            row["sales_difference"] = float(row["sales_difference"])
            row["stockout_mean_sales"] = float(row["stockout_mean_sales"])
            row["normal_mean_sales"] = float(row["normal_mean_sales"])
            rows.append(row)

    return rows

def summarize(rows):
    values = np.array([r["sales_difference"] for r in rows], dtype=float)

    if len(values) == 0:
        return {"series_count": 0}

    return {
        "series_count": len(rows),
        "mean_difference": round(float(np.mean(values)), 6),
        "median_difference": round(float(np.median(values)), 6),
        "negative_count": int(np.sum(values < 0)),
        "positive_count": int(np.sum(values > 0)),
        "equal_count": int(np.sum(values == 0)),
        "P5": round(float(np.percentile(values, 5)), 6),
        "P25": round(float(np.percentile(values, 25)), 6),
        "P50": round(float(np.percentile(values, 50)), 6),
        "P75": round(float(np.percentile(values, 75)), 6),
        "P95": round(float(np.percentile(values, 95)), 6),
        "minimum": round(float(np.min(values)), 6),
        "maximum": round(float(np.max(values)), 6),
    }

def main(name):
    rows = load_rows(name)

    negative = sorted(rows, key=lambda r: r["sales_difference"])[:25]
    positive = sorted(rows, key=lambda r: r["sales_difference"], reverse=True)[:25]

    columns = [
        "store_id", "product_id", "stockout_days", "normal_days",
        "stockout_mean_sales", "normal_mean_sales", "sales_difference"
    ]

    for label, selected in [("lowest", negative), ("highest", positive)]:
        path = os.path.join(BASE, f"extreme_{label}_{name}.csv")
        with open(path, "w", encoding="utf-8-sig", newline="") as f:
            writer = csv.DictWriter(f, fieldnames=columns)
            writer.writeheader()
            writer.writerows([{k: r[k] for k in columns} for r in selected])

    result = {
        "dataset": name,
        "all_series": summarize(rows),
        "minimum_5_days_each_condition": summarize([
            r for r in rows
            if r["stockout_days"] >= 5 and r["normal_days"] >= 5
        ]),
        "minimum_10_days_each_condition": summarize([
            r for r in rows
            if r["stockout_days"] >= 10 and r["normal_days"] >= 10
        ]),
        "extreme_negative_25": negative,
        "extreme_positive_25": positive,
    }

    return result

results = {name: main(name) for name in DATASETS}

output = os.path.join(BASE, "EXTREME_SERIES_AND_SAMPLE_SENSITIVITY.json")
with open(output, "w", encoding="utf-8") as f:
    json.dump(results, f, indent=2, ensure_ascii=False)

for name, result in results.items():
    print(f"\n========== {name.upper()} ==========")
    for key in [
        "all_series",
        "minimum_5_days_each_condition",
        "minimum_10_days_each_condition"
    ]:
        print(f"\n--- {key} ---")
        print(json.dumps(result[key], indent=2))

    print("\nLowest 5 differences:")
    for row in result["extreme_negative_25"][:5]:
        print(
            row["store_id"], row["product_id"],
            "stockout_days=", row["stockout_days"],
            "normal_days=", row["normal_days"],
            "difference=", row["sales_difference"]
        )

    print("\nHighest 5 differences:")
    for row in result["extreme_positive_25"][:5]:
        print(
            row["store_id"], row["product_id"],
            "stockout_days=", row["stockout_days"],
            "normal_days=", row["normal_days"],
            "difference=", row["sales_difference"]
        )

print(f"\nSaved: {output}")
print("FINAL RESULT: SUCCESS")
