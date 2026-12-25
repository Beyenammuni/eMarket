import numpy as np
import pyarrow.parquet as pq

BASE = "research-data/external/FreshRetailNet-50K"

def load_series(filename):
    parts = []

    pf = pq.ParquetFile(f"{BASE}/{filename}")

    for batch in pf.iter_batches(
        batch_size=250_000,
        columns=["store_id", "product_id"]
    ):
        pairs = np.column_stack([
            batch.column("store_id").to_numpy(),
            batch.column("product_id").to_numpy()
        ])
        parts.append(pairs)

    return np.unique(np.concatenate(parts), axis=0)

train = load_series("train.parquet")
eval_data = load_series("eval.parquet")

train_only = np.setdiff1d(
    train.view([("store", np.int64), ("product", np.int64)]),
    eval_data.view([("store", np.int64), ("product", np.int64)])
)

eval_only = np.setdiff1d(
    eval_data.view([("store", np.int64), ("product", np.int64)]),
    train.view([("store", np.int64), ("product", np.int64)])
)

print("TRAIN SERIES:", len(train))
print("EVAL SERIES:", len(eval_data))
print("SERIES ONLY IN TRAIN:", len(train_only))
print("SERIES ONLY IN EVAL:", len(eval_only))
print("SAME SERIES SET:", len(train_only) == 0 and len(eval_only) == 0)
