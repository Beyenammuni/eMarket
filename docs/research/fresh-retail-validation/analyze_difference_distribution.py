import csv
import json
import os
import numpy as np

BASE = "docs/research/fresh-retail-validation/analysis"
FILES = {
    "train": os.path.join(BASE, "within_series_train.csv"),
    "eval": os.path.join(BASE, "within_series_eval.csv"),
}

def analyze(name, path):
    differences = []

    with open(path, "r", encoding="utf-8-sig", newline="") as f:
        for row in csv.DictReader(f):
            value = float(row["sales_difference"])
            if np.isfinite(value):
                differences.append(value)

    values = np.asarray(differences, dtype=float)
    if len(values) == 0:
        raise ValueError(f"No valid differences found in {path}")

    percentiles = [5, 10, 25, 50, 75, 90, 95]
    quantiles = {
        f"P{p}": round(float(np.percentile(values, p)), 6)
        for p in percentiles
    }

    negative = values < 0
    positive = values > 0
    equal = values == 0

    p5 = np.percentile(values, 5)
    p95 = np.percentile(values, 95)

    result = {
        "dataset": name,
        "series_count": int(len(values)),
        "mean": round(float(np.mean(values)), 6),
        "median": round(float(np.median(values)), 6),
        "standard_deviation": round(float(np.std(values, ddof=1)), 6),
        "minimum": round(float(np.min(values)), 6),
        "maximum": round(float(np.max(values)), 6),
        "negative_count": int(np.sum(negative)),
        "negative_percent": round(float(np.mean(negative) * 100), 4),
        "positive_count": int(np.sum(positive)),
        "positive_percent": round(float(np.mean(positive) * 100), 4),
        "equal_count": int(np.sum(equal)),
        "extreme_negative_count_at_or_below_P5": int(np.sum(values <= p5)),
        "extreme_positive_count_at_or_above_P95": int(np.sum(values >= p95)),
        "quantiles": quantiles,
    }

    return result

results = {
    name: analyze(name, path)
    for name, path in FILES.items()
}

output = os.path.join(BASE, "WITHIN_SERIES_DIFFERENCE_DISTRIBUTION.json")

with open(output, "w", encoding="utf-8") as f:
    json.dump(results, f, indent=2, ensure_ascii=False)

for name, result in results.items():
    print(f"\n========== {name.upper()} ==========")
    print(json.dumps(result, indent=2, ensure_ascii=False))

print(f"\nSaved: {output}")
print("FINAL RESULT: SUCCESS")
