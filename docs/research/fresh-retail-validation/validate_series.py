import json
import numpy as np
import pyarrow.parquet as pq

BASE = "research-data/external/FreshRetailNet-50K"

FILES = {
    "train": {
        "path": f"{BASE}/train.parquet",
        "expected_days": 90,
        "start": "2024-03-28",
        "end": "2024-06-25"
    },
    "eval": {
        "path": f"{BASE}/eval.parquet",
        "expected_days": 7,
        "start": "2024-06-26",
        "end": "2024-07-02"
    }
}

def validate(name, config):
    parquet = pq.ParquetFile(config["path"])

    stores_parts = []
    products_parts = []
    dates_parts = []

    for batch in parquet.iter_batches(
        batch_size=250_000,
        columns=["store_id", "product_id", "dt"]
    ):
        stores_parts.append(
            batch.column("store_id").to_numpy()
        )
        products_parts.append(
            batch.column("product_id").to_numpy()
        )
        dates_parts.append(
            np.array(
                batch.column("dt").to_pylist(),
                dtype="datetime64[D]"
            )
        )

    stores = np.concatenate(stores_parts)
    products = np.concatenate(products_parts)
    dates = np.concatenate(dates_parts)

    # Sort by store, product, then date.
    order = np.lexsort((dates, products, stores))

    s = stores[order]
    p = products[order]
    d = dates[order]

    # Detect duplicate (store_id, product_id, dt) keys.
    duplicate_mask = (
        (s[1:] == s[:-1]) &
        (p[1:] == p[:-1]) &
        (d[1:] == d[:-1])
    )

    duplicate_count = int(np.count_nonzero(duplicate_mask))

    duplicate_examples = []
    for i in np.flatnonzero(duplicate_mask)[:10]:
        duplicate_examples.append({
            "store_id": int(s[i]),
            "product_id": int(p[i]),
            "dt": str(d[i])
        })

    # Identify individual store-product series.
    boundaries = np.flatnonzero(
        (s[1:] != s[:-1]) |
        (p[1:] != p[:-1])
    ) + 1

    starts = np.concatenate(([0], boundaries))
    ends = np.concatenate((boundaries, [len(s)]))

    counts = ends - starts
    first_dates = d[starts]
    last_dates = d[ends - 1]

    expected_start = np.datetime64(config["start"])
    expected_end = np.datetime64(config["end"])
    expected_days = config["expected_days"]

    bad_mask = (
        (counts != expected_days) |
        (first_dates != expected_start) |
        (last_dates != expected_end)
    )

    bad_indices = np.flatnonzero(bad_mask)

    bad_examples = []
    for i in bad_indices[:10]:
        bad_examples.append({
            "store_id": int(s[starts[i]]),
            "product_id": int(p[starts[i]]),
            "row_count": int(counts[i]),
            "first_date": str(first_dates[i]),
            "last_date": str(last_dates[i])
        })

    result = {
        "dataset": name,
        "total_rows": int(len(s)),
        "distinct_stores": int(np.unique(s).size),
        "distinct_products": int(np.unique(p).size),
        "distinct_series": int(len(starts)),
        "duplicate_keys": duplicate_count,
        "expected_days_per_series": expected_days,
        "series_with_expected_row_count": int(
            np.count_nonzero(counts == expected_days)
        ),
        "series_with_incorrect_row_count": int(
            np.count_nonzero(counts != expected_days)
        ),
        "series_with_incorrect_date_range": int(
            np.count_nonzero(
                (first_dates != expected_start) |
                (last_dates != expected_end)
            )
        ),
        "series_failing_checks": int(len(bad_indices)),
        "duplicate_examples": duplicate_examples,
        "incomplete_series_examples": bad_examples
    }

    result["passed"] = (
        duplicate_count == 0 and
        len(bad_indices) == 0
    )

    return result


results = {}

for name, config in FILES.items():
    results[name] = validate(name, config)

print(json.dumps(results, indent=2, ensure_ascii=False))

print("\nFINAL RESULT:",
      "PASS" if all(x["passed"] for x in results.values())
      else "FAIL")
