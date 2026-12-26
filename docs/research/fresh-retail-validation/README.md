# FreshRetailNet-50K External Validation

## Purpose

This research track evaluates stockout-censored demand estimation using the independently published FreshRetailNet-50K dataset.

It is separate from:
- Previous synthetic Pazora retail simulations.
- Batman Sanal Market public catalog observations.
- Production merchant analytics and replenishment workflows.

## Research question

Can a demand-recovery method estimate demand hidden by stockouts more accurately than a baseline that treats observed sales as demand?

## Evidence status

| Item | Status |
|---|---|
| Dataset source identified | Verified |
| Dataset license identified | CC BY 4.0, as declared by publisher |
| Dataset downloaded locally | Verified |
| Dataset integrity verified | Verified (SHA-256) |
| Data quality assessed | Not yet |
| Experiments executed | Not yet |
| Results | Not available |
| Production integration | Not authorized by this research track |

## Documents

- [Dataset source and license](DATASET_SOURCE_AND_LICENSE.md)
- [Experiment protocol](EXPERIMENT_PROTOCOL.md)
- [Limitations](LIMITATIONS.md)

## Non-claims

This experiment does not establish:
- Full replenishment policy effectiveness.
- FEFO or lot-level expiry performance.
- Supplier lead-time or MOQ optimization.
- Performance on Pazora merchants.
- Commercial impact in Turkey.

## Change log

### Initial documentation

The research track was created before downloading or processing the dataset.
No experimental result is claimed at this stage.



### Dataset download and integrity verification

On 2026-12-25, the official train and eval Parquet files were downloaded from the pinned dataset revision.

Both files passed SHA-256 verification against the publisher's published hashes.

- Source revision: 08c1fab7f9257bc73679d415d65d644165d351d4
- Local path: research-data/external/FreshRetailNet-50K/
- train.parquet: 106436287 bytes
- eval.parquet: 8440124 bytes

Raw dataset files remain excluded from Git. Data quality assessment and experiments are still pending. No experimental result is claimed.
