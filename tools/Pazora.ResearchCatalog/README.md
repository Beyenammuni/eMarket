# Pazora Research Catalog

This is an isolated, file-based research utility. It is deliberately not referenced by the API, does not use Entity Framework, does not resolve AppDbContext, and does not call product creation or stock commands.

It maintains two physically separate datasets:

- public-catalog-snapshots/: observed public product details and product variants, source URLs, category paths, prices, availability, capture time, import time, and a SHA-256 content fingerprint.
- synthetic-daily-sales/: simulated daily quantities and revenue generated for algorithm testing. Every dataset is explicitly marked synthetic and links to the catalog snapshot used as its product/price reference.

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

## Safety boundary

- No connection string is read.
- No database provider or EF Core package is referenced.
- No API endpoint or background worker is registered.
- No Product, Category, ProductRepository, or CreateProductCommandHandler is called.
- No external catalog item is published to a seller storefront.
- Do not use synthetic records for actual inventory, procurement, financial reporting, or claims about Batman Sanal Market.

The research-data directory should be kept outside the application database and excluded from source control when it contains collected source data.
