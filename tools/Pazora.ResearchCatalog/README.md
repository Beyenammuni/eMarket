# Pazora Research Catalog

This is an isolated, file-based research utility. It is deliberately not referenced by the API, does not use Entity Framework, does not resolve AppDbContext, and does not call product creation or stock commands.

It maintains two physically separate datasets:

- public-catalog-snapshots/: observed public product details and product variants, source URLs, category paths, prices, availability, capture time, import time, and a SHA-256 content fingerprint.
- synthetic-daily-sales/: v1 simulated daily quantities and revenue generated for pipeline testing. Every dataset is explicitly marked synthetic and links to the catalog snapshot used as its product/price reference.
- synthetic-demand-simulations-v2/: v2 scenario datasets separating latent demand, simulated inventory, realized sales, and lost sales.

## Input contract

Prepare a UTF-8 JSON file matching sample.catalog-import.json. The source must be identified, the capture timestamp must be supplied, and each product must have a source-specific external ID, name, category path, price, three-letter currency code, and availability value (unknown, inStock, or outOfStock). Optional variants have their own external IDs, names, unit labels, barcodes, prices, currencies, availability, and product URLs. URLs must be absolute HTTP(S) URLs.

Only import data that you are authorized to collect and retain. This utility does not scrape websites or bypass access controls; collection and normalization happen before this import step.

## Import a public catalog snapshot

```powershell
dotnet run --project tools/Pazora.ResearchCatalog -- import .\tools\Pazora.ResearchCatalog\sample.catalog-import.json .\research-data
```

The command creates a new file under research-data/public-catalog-snapshots. Existing snapshots are never overwritten; duplicate snapshot IDs fail rather than silently replacing a prior observation.

## Generate synthetic daily sales

```powershell
dotnet run --project tools/Pazora.ResearchCatalog -- generate-sales .\research-data\public-catalog-snapshots\<snapshot-file>.json .\research-data 2026-01-01 2026-01-30 4201 --confirm-synthetic-only
```

The generator uses the supplied seed so quantities are reproducible. It copies observed product names and product/variant prices as reference attributes, and creates a separate synthetic series for each variant where variants exist. Quantities and revenue are generated values. They are not retailer sales and must not be used as factual demand evidence.

## Version 2: synthetic demand and inventory simulation

Version 2 is a separate simulation model. It does not change or overwrite the original `generate-sales` v1 command or any existing dataset.

Generate a v2 scenario:

```powershell
dotnet run --project tools/Pazora.ResearchCatalog -- generate-simulation-v2 .\research-data\public-catalog-snapshots\<snapshot-file>.json .\research-data 2026-01-01 2026-01-30 4201 --confirm-synthetic-only .\tools\Pazora.ResearchCatalog\sample.synthetic-demand-options-v2.json
```

V2 writes a new append-only JSON file under `research-data/synthetic-demand-simulations-v2/`. Its records distinguish:

- `LatentDemandQuantity`: simulated demand before inventory constraints.
- `OpeningInventoryQuantity` and `ReplenishmentQuantity`: simulated inventory assumptions.
- `AvailableInventoryQuantity`: opening inventory plus replenishment.
- `RealizedSalesQuantity`: the lesser of latent demand and available inventory.
- `LostSalesQuantity`: latent demand that could not be fulfilled.
- `ClosingInventoryQuantity`: available inventory less realized sales.

The default assumptions are deliberately visible in the dataset metadata: baseline mean demand 2 units per item/day, initial inventory 20 units, daily replenishment 5 units, maximum inventory 30 units, a 5% annual linear trend, a generic smooth annual seasonal component, and Sunday-to-Saturday multipliers. Optional per-item/day promotion probability, discount, price elasticity, and product/category multipliers are configurable through the generator API or the optional JSON configuration argument. The checked-in `sample.synthetic-demand-options-v2.json` documents every default parameter. Promotions and their prices are simulated, not observed.

The source catalog's `inStock`/`outOfStock` field is a single point-in-time observation. V2 intentionally does not reinterpret it as historical inventory or historical stockouts. Inventory is generated only from the explicit simulation parameters.

### Interpretation and limitations

- V2 is a reproducible scenario generator for testing data pipelines, inventory constraints, forecasting code, and experiment design.
- Its demand, inventory, replenishment, weekday effects, trend, seasonality, promotions, and realized sales are assumptions. They are not Batman Sanal Market observations.
- A single public catalog snapshot cannot identify actual demand rates, price elasticity, promotion response, historical availability, replenishment policies, or lost sales.
- The default parameters are illustrative starting values, not fitted estimates. They must be calibrated using authorized historical transaction and inventory data before any real-world forecasting evaluation.
- Do not report model accuracy on V2 as real-world forecasting accuracy. Use real held-out historical sales for that claim.
- The same snapshot, date range, options, and seed produce the same ordered records using the versioned `FNV-1a32 + SplitMix64-v1` pseudo-random algorithm. Dataset IDs and generation timestamps are metadata and naturally differ between separate runs.
- The current version uses a Poisson demand assumption and a single daily inventory bucket per product variant. It does not model customer-level behavior, supplier lead times, intraday stock movements, substitutions, or returns.

## Safety boundary

- No connection string is read.
- No database provider or EF Core package is referenced.
- No API endpoint or background worker is registered.
- No Product, Category, ProductRepository, or CreateProductCommandHandler is called.
- No external catalog item is published to a seller storefront.
- Do not use synthetic records for actual inventory, procurement, financial reporting, or claims about Batman Sanal Market.

The research-data directory should be kept outside the application database and excluded from source control when it contains collected source data.


## Replenishment policy replay (V2 synthetic scenarios)

After generating a V2 simulation dataset, replay a periodic-review `(s, S)` policy against its synthetic latent-demand series:

```powershell
dotnet run --project tools/Pazora.ResearchCatalog -- replay-simulation-v2 .\\research-data\\synthetic-demand-simulations-v2\\<dataset-id>.json .\\tools\\Pazora.ResearchCatalog\\sample.synthetic-replenishment-replay-options.json .\\research-data\\synthetic-replenishment-replays\\<scenario-id>.json
```

The replay forecast is an explicit input fixed before the simulation. The policy does not read future latent demand when placing orders. Change `leadTimeDays`, `initialInventoryUnits`, `supplierCapacityPerOrderUnits`, `safetyStockUnits`, or `demandMultiplier` to run controlled scenarios. `demandMultiplier` changes the simulated demand environment but does not change the policy's configured forecast.

Outputs include fill rate, lost sales, stockout days, average/ending inventory, orders, units ordered, supplier-capacity shortfall, holding cost, and outstanding pipeline. Every result is marked `SYNTHETIC SCENARIO ONLY`; these metrics are not commercial accuracy or retailer performance evidence.


## Replenishment scenario comparison and baselines

Use a single V2 synthetic dataset to compare policies and controlled input changes on identical demand:

```powershell
dotnet run --project tools/Pazora.ResearchCatalog -- compare-replenishment-v2 .\\research-data\\synthetic-demand-simulations-v2\\<dataset-id>.json .\\tools\\Pazora.ResearchCatalog\\sample.synthetic-replenishment-scenarios.json .\\research-data\\synthetic-replenishment-comparisons\\<comparison-id>.json
```

The checked-in scenario set includes three policy comparators:
- `noReplenishment`: no purchase orders; a lower-bound operational baseline.
- `fixedOrderQuantity`: an `(s, Q)` reorder-point policy with a fixed order quantity.
- `orderUpToLevel`: the proposed `(s, S)` order-up-to policy.

It also varies supplier lead time, initial inventory, demand multiplier, and per-order supplier capacity. All scenarios use the same dataset and report fill rate, lost sales, stockout days, average/ending inventory, orders, supplier-capacity shortfall, holding cost, and outstanding pipeline. The comparison is synthetic and does not establish retailer performance.


## Stockout-censoring evaluation (V2 synthetic only)

Run the evaluator against a generated V2 dataset:

```powershell
dotnet run --project tools/Pazora.ResearchCatalog -- evaluate-stockout-censoring-v2 .\research-data\synthetic-demand-simulations-v2\<dataset-id>.json .\research-data\synthetic-stockout-censoring\<report-id>.json
```

The evaluator uses the V2 simulated `LatentDemandQuantity` as known ground truth and compares it with `RealizedSalesQuantity` after inventory constraints. It reports lost units, censored product-days, and the lost-demand share. It also performs chronological rolling evaluation: a forecast trained on realized sales is scored against future latent demand and compared with an oracle diagnostic trained on latent demand history.

The latent-demand oracle is not deployable because real merchants do not observe latent demand during stockouts. Its only purpose is to quantify the forecast distortion caused by sales censoring in a controlled simulation. All output is marked `SYNTHETIC CENSORING EXPERIMENT ONLY`.

This experiment does **not** establish real merchant stockout periods or lost demand. The production sales source still lacks historical product/branch availability snapshots and failed-demand observations. Real-world evaluation requires authorized inventory availability/receipt history or a prospective stock-availability event log; zero realized sales must not be reinterpreted as zero demand.
