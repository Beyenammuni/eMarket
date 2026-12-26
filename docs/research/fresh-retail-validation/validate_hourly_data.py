from __future__ import annotations

import argparse
import json
import math
from pathlib import Path
from typing import Any

import pyarrow.parquet as pq


BASE_DIR = Path("research-data/external/FreshRetailNet-50K")
DEFAULT_FILES = {
    "train": BASE_DIR / "train.parquet",
    "eval": BASE_DIR / "eval.parquet",
}
HOURLY_COLUMNS = ("hours_sale", "hours_stock_status")
KEY_COLUMNS = ("store_id", "product_id", "dt")
REQUIRED_COLUMNS = (
    *KEY_COLUMNS,
    "sale_amount",
    "stock_hour6_22_cnt",
    *HOURLY_COLUMNS,
)
HOURS_PER_DAY = 24
STOCKOUT_WINDOW_START = 6
STOCKOUT_WINDOW_END = 22  # Python slice end is exclusive: hours 06 through 21.
FLOAT_ABS_TOLERANCE = 1e-9
EXAMPLE_LIMIT = 10


def _is_finite_number(value: Any) -> bool:
    return isinstance(value, (int, float)) and math.isfinite(float(value))


def _example(
    row_index: int,
    store_id: Any,
    product_id: Any,
    date: Any,
    issue: str,
) -> dict[str, Any]:
    return {
        "row_index": row_index,
        "store_id": store_id,
        "product_id": product_id,
        "dt": date,
        "issue": issue,
    }


def validate_file(path: Path, split_name: str, batch_size: int) -> dict[str, Any]:
    if not path.is_file():
        raise FileNotFoundError(f"{split_name} Parquet file not found: {path}")

    parquet = pq.ParquetFile(path)
    available_columns = set(parquet.schema_arrow.names)
    missing_columns = sorted(set(REQUIRED_COLUMNS) - available_columns)
    if missing_columns:
        raise ValueError(
            f"{split_name} is missing required columns: {missing_columns}"
        )

    schema = parquet.schema_arrow
    for column_name in HOURLY_COLUMNS:
        if not (
            hasattr(schema.field(column_name).type, "value_type")
            and schema.field(column_name).type.value_type is not None
        ):
            raise TypeError(
                f"{split_name}.{column_name} is not an Arrow list/large_list column"
            )

    counters: dict[str, int] = {
        "rows_scanned": 0,
        "null_store_id": 0,
        "null_product_id": 0,
        "null_dt": 0,
        "null_sale_amount": 0,
        "null_stock_hour6_22_cnt": 0,
        "null_hours_sale_lists": 0,
        "null_hours_stock_status_lists": 0,
        "hours_sale_wrong_length": 0,
        "hours_stock_status_wrong_length": 0,
        "hours_sale_null_elements": 0,
        "hours_stock_status_null_elements": 0,
        "hours_sale_non_finite_elements": 0,
        "hours_sale_negative_elements": 0,
        "hours_stock_status_non_binary_elements": 0,
        "daily_sales_non_finite": 0,
        "daily_sales_negative": 0,
        "stockout_counter_non_integer_or_out_of_range": 0,
        "daily_hourly_sales_mismatches": 0,
        "stockout_counter_mismatches": 0,
    }
    examples: list[dict[str, Any]] = []
    global_row_index = 0

    def record(issue: str, row_index: int, store_id: Any, product_id: Any, date: Any) -> None:
        if len(examples) < EXAMPLE_LIMIT:
            examples.append(
                _example(row_index, store_id, product_id, date, issue)
            )

    for batch in parquet.iter_batches(
        batch_size=batch_size,
        columns=list(REQUIRED_COLUMNS),
        use_threads=True,
    ):
        columns = {
            name: batch.column(batch.schema.get_field_index(name)).to_pylist()
            for name in REQUIRED_COLUMNS
        }

        for offset in range(batch.num_rows):
            row_index = global_row_index + offset
            store_id = columns["store_id"][offset]
            product_id = columns["product_id"][offset]
            date = columns["dt"][offset]
            daily_sales = columns["sale_amount"][offset]
            stockout_count = columns["stock_hour6_22_cnt"][offset]
            hourly_sales = columns["hours_sale"][offset]
            hourly_status = columns["hours_stock_status"][offset]
            counters["rows_scanned"] += 1

            for name, value in (
                ("store_id", store_id),
                ("product_id", product_id),
                ("dt", date),
                ("sale_amount", daily_sales),
                ("stock_hour6_22_cnt", stockout_count),
            ):
                if value is None:
                    counters[f"null_{name}"] += 1
                    record(f"null_{name}", row_index, store_id, product_id, date)

            if daily_sales is not None:
                if not _is_finite_number(daily_sales):
                    counters["daily_sales_non_finite"] += 1
                    record("daily_sales_non_finite", row_index, store_id, product_id, date)
                elif daily_sales < 0:
                    counters["daily_sales_negative"] += 1
                    record("daily_sales_negative", row_index, store_id, product_id, date)

            if stockout_count is not None:
                if (
                    isinstance(stockout_count, bool)
                    or not isinstance(stockout_count, int)
                    or not 0 <= stockout_count <= 16
                ):
                    counters["stockout_counter_non_integer_or_out_of_range"] += 1
                    record(
                        "stockout_counter_non_integer_or_out_of_range",
                        row_index,
                        store_id,
                        product_id,
                        date,
                    )

            sales_valid = isinstance(hourly_sales, list) and len(hourly_sales) == HOURS_PER_DAY
            status_valid = isinstance(hourly_status, list) and len(hourly_status) == HOURS_PER_DAY

            if hourly_sales is None:
                counters["null_hours_sale_lists"] += 1
                record("null_hours_sale_lists", row_index, store_id, product_id, date)
            elif not isinstance(hourly_sales, list):
                counters["hours_sale_wrong_length"] += 1
                record("hours_sale_not_a_list", row_index, store_id, product_id, date)
            elif len(hourly_sales) != HOURS_PER_DAY:
                counters["hours_sale_wrong_length"] += 1
                record("hours_sale_wrong_length", row_index, store_id, product_id, date)

            if hourly_status is None:
                counters["null_hours_stock_status_lists"] += 1
                record(
                    "null_hours_stock_status_lists",
                    row_index,
                    store_id,
                    product_id,
                    date,
                )
            elif not isinstance(hourly_status, list):
                counters["hours_stock_status_wrong_length"] += 1
                record(
                    "hours_stock_status_not_a_list",
                    row_index,
                    store_id,
                    product_id,
                    date,
                )
            elif len(hourly_status) != HOURS_PER_DAY:
                counters["hours_stock_status_wrong_length"] += 1
                record(
                    "hours_stock_status_wrong_length",
                    row_index,
                    store_id,
                    product_id,
                    date,
                )

            if isinstance(hourly_sales, list):
                null_count = sum(value is None for value in hourly_sales)
                counters["hours_sale_null_elements"] += null_count
                if null_count:
                    record("hours_sale_null_elements", row_index, store_id, product_id, date)

                non_finite_count = sum(
                    value is not None and not _is_finite_number(value)
                    for value in hourly_sales
                )
                counters["hours_sale_non_finite_elements"] += non_finite_count
                if non_finite_count:
                    record("hours_sale_non_finite_elements", row_index, store_id, product_id, date)

                negative_count = sum(
                    _is_finite_number(value) and value < 0
                    for value in hourly_sales
                )
                counters["hours_sale_negative_elements"] += negative_count
                if negative_count:
                    record("hours_sale_negative_elements", row_index, store_id, product_id, date)

                if (
                    sales_valid
                    and all(_is_finite_number(value) for value in hourly_sales)
                    and _is_finite_number(daily_sales)
                ):
                    hourly_total = math.fsum(float(value) for value in hourly_sales)
                    if not math.isclose(
                        hourly_total,
                        float(daily_sales),
                        rel_tol=0.0,
                        abs_tol=FLOAT_ABS_TOLERANCE,
                    ):
                        counters["daily_hourly_sales_mismatches"] += 1
                        record(
                            "daily_hourly_sales_mismatch",
                            row_index,
                            store_id,
                            product_id,
                            date,
                        )

            if isinstance(hourly_status, list):
                null_count = sum(value is None for value in hourly_status)
                counters["hours_stock_status_null_elements"] += null_count
                if null_count:
                    record(
                        "hours_stock_status_null_elements",
                        row_index,
                        store_id,
                        product_id,
                        date,
                    )

                non_binary_count = sum(
                    value is not None
                    and (
                        isinstance(value, bool)
                        or not isinstance(value, int)
                        or value not in (0, 1)
                    )
                    for value in hourly_status
                )
                counters["hours_stock_status_non_binary_elements"] += non_binary_count
                if non_binary_count:
                    record(
                        "hours_stock_status_non_binary_elements",
                        row_index,
                        store_id,
                        product_id,
                        date,
                    )

                if (
                    status_valid
                    and all(
                        isinstance(value, int)
                        and not isinstance(value, bool)
                        and value in (0, 1)
                        for value in hourly_status
                    )
                    and isinstance(stockout_count, int)
                    and not isinstance(stockout_count, bool)
                    and 0 <= stockout_count <= 16
                ):
                    calculated_count = sum(
                        hourly_status[STOCKOUT_WINDOW_START:STOCKOUT_WINDOW_END]
                    )
                    if calculated_count != stockout_count:
                        counters["stockout_counter_mismatches"] += 1
                        record(
                            "stockout_counter_mismatch",
                            row_index,
                            store_id,
                            product_id,
                            date,
                        )

        global_row_index += batch.num_rows

    issue_keys = [key for key in counters if key not in ("rows_scanned",)]
    issue_totals = {key: counters[key] for key in issue_keys}
    passed = all(value == 0 for value in issue_totals.values())

    return {
        "split": split_name,
        "file": str(path),
        "rows_scanned": counters["rows_scanned"],
        "passed": passed,
        "checks": counters,
        "examples": examples,
        "sales_sum_tolerance": {
            "absolute": FLOAT_ABS_TOLERANCE,
            "relative": 0.0,
            "reason": "Float64 summation tolerance; the source data stores normalized hourly and daily quantities.",
        },
        "stockout_definition": {
            "status_value_out_of_stock": 1,
            "status_value_in_stock": 0,
            "counted_hours": "06:00 through 21:00",
            "slice": "[6:22]",
        },
    }


def main() -> int:
    parser = argparse.ArgumentParser(
        description=(
            "Stream-validate FreshRetailNet-50K hourly sales and stockout vectors "
            "against their daily aggregate fields."
        )
    )
    parser.add_argument("--train", type=Path, default=DEFAULT_FILES["train"])
    parser.add_argument("--eval", type=Path, default=DEFAULT_FILES["eval"])
    parser.add_argument("--batch-size", type=int, default=25_000)
    parser.add_argument(
        "--output",
        type=Path,
        default=Path("docs/research/fresh-retail-validation/hourly-validation-results.json"),
    )
    args = parser.parse_args()

    if args.batch_size <= 0:
        parser.error("--batch-size must be greater than zero")

    results = {
        "dataset": "FreshRetailNet-50K",
        "validation": "hourly_nested_values_and_daily_reconciliation",
        "batch_size": args.batch_size,
        "splits": [],
    }

    for split_name, path in (("train", args.train), ("eval", args.eval)):
        results["splits"].append(
            validate_file(path, split_name, args.batch_size)
        )

    results["passed"] = all(split["passed"] for split in results["splits"])

    args.output.parent.mkdir(parents=True, exist_ok=True)
    args.output.write_text(
        json.dumps(results, indent=2, ensure_ascii=False) + "\n",
        encoding="utf-8",
    )
    print(json.dumps(results, indent=2, ensure_ascii=False))
    print("\nFINAL RESULT:", "PASS" if results["passed"] else "FAIL")
    print(f"Report: {args.output}")

    return 0 if results["passed"] else 1


if __name__ == "__main__":
    raise SystemExit(main())
