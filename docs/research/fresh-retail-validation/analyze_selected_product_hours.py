import os
import numpy as np
import pyarrow.parquet as pq

BASE = "research-data/external/FreshRetailNet-50K"
PRODUCTS = [267, 4]

BINS = [
    ("0 hours", 0, 0),
    ("1-4 hours", 1, 4),
    ("5-8 hours", 5, 8),
    ("9-12 hours", 9, 12),
    ("13-16 hours", 13, 16),
]

for dataset in ["train", "eval"]:
    path = os.path.join(BASE, f"{dataset}.parquet")
    print(f"\n========== {dataset.upper()} ==========")

    pf = pq.ParquetFile(path)
    collected = {p: [] for p in PRODUCTS}

    for batch in pf.iter_batches(
        batch_size=250000,
        columns=[
            "product_id",
            "sale_amount",
            "stock_hour6_22_cnt",
            "discount"
        ]
    ):
        data = batch.to_pydict()

        for i, product in enumerate(data["product_id"]):
            if product not in collected:
                continue

            collected[product].append((
                float(data["sale_amount"][i]),
                int(data["stock_hour6_22_cnt"][i]),
                float(data["discount"][i])
            ))

    for product in PRODUCTS:
        values = np.asarray(collected[product], dtype=float)

        print(f"\n--- Product {product} ---")
        print("Total daily rows:", len(values))
        print(
            f"{'Stockout hours':<16}"
            f"{'Rows':>10}"
            f"{'Avg sales':>14}"
            f"{'Median sales':>16}"
            f"{'Avg discount':>16}"
        )

        for label, low, high in BINS:
            selected = values[
                (values[:, 1] >= low) &
                (values[:, 1] <= high)
            ]

            if len(selected) == 0:
                continue

            print(
                f"{label:<16}"
                f"{len(selected):>10}"
                f"{np.mean(selected[:, 0]):>14.4f}"
                f"{np.median(selected[:, 0]):>16.4f}"
                f"{np.mean(selected[:, 2]):>16.4f}"
            )

print("\nFINAL RESULT: SUCCESS")
