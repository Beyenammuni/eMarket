# Dataset Source and License

## Primary source

- Dataset: FreshRetailNet-50K
- Publisher: Dingdong-Inc
- Official dataset page:
  https://huggingface.co/datasets/Dingdong-Inc/FreshRetailNet-50K
- Dataset version declared by its dataset card: 1.0
- Release date declared by its dataset card: 2025-05-08
- Declared license: Creative Commons Attribution 4.0 International (CC BY 4.0)
- License text:
  https://creativecommons.org/licenses/by/4.0/

## Scientific publication

Wang, Y., Gu, J., Long, L., Li, X., Shen, L., Fu, Z., Zhou, X., and Jiang, X. (2025).

FreshRetailNet-50K: A Stockout-Annotated Censored Demand Dataset for Latent Demand Recovery and Forecasting in Fresh Retail.

arXiv:2505.16319

https://arxiv.org/abs/2505.16319

## Official reference implementation

https://github.com/Dingdong-Inc/frn-50k-baseline

## Published dataset characteristics

The paper describes:
- 50,000 store-product time series.
- 90-day observation windows.
- 898 stores.
- 18 cities.
- Hourly sales and stockout annotations.
- Promotional and contextual variables.

The dataset card reports approximately 4,850,000 rows and a dataset size of approximately 115 MB.

## Metadata discrepancy

The paper abstract reports 863 perishable SKUs.
The dataset card reports 865 perishable SKUs.

This discrepancy is intentionally preserved. The actual number of distinct product identifiers must be measured from the downloaded files and reported separately.

## License handling

The publisher declares CC BY 4.0. Any redistribution or publication must preserve attribution and comply with the license.

The license declaration is not a legal opinion. Recheck the publisher's current dataset card and license before external redistribution or commercial use.

## Download and integrity status

- Download performed: Yes
- Download date: 2026-12-25
- Source revision: 08c1fab7f9257bc73679d415d65d644165d351d4
- Local storage path: research-data/external/FreshRetailNet-50K/

### Downloaded artifacts

| File | Size (bytes) | SHA-256 |
|---|---:|---|
| train.parquet | 106436287 | 6706832db892bbae4969c19d87e07975d2543d2ba7d7d4756360654785de5a3d |
| eval.parquet | 8440124 | 1b118840664280c6b88bffc84c80ee1f54c05d911e354b7599e5da10995e960e |

- Integrity verification: Passed for both files.
- Hashes were compared against the publisher's published SHA-256 values.
- Data quality assessment: Pending.
- Experiments: Not started.

The downloaded files are local research artifacts. They must not be confused with Pazora merchant data or committed to the Git repository.
