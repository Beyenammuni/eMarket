# Batman Sanal Market — public catalog snapshot

This fixture captures a **partial, publicly visible catalog sample** from Batman Sanal Market for isolated eMarket development and data-mapping tests.

## Files

- `batman-sanal-market.public-catalog.json`: 43 public product listing observations with Turkish product names, displayed TRY prices, category labels, conservative availability labels, source page URLs, and observation metadata.

## Data semantics

- `availability=available_to_order`: the public page displayed an add-to-cart action.
- `availability=sold_out`: the public page explicitly displayed a sold-out label.
- `availability=listed`: the product was listed, but the captured listing did not prove stock availability.
- `stockQuantity`, `sku`, `barcode`, and `unitOrPackage` are null when not reliably available from the captured public page.
- Prices are displayed listing prices, not historical price series.

## Important restrictions

This data is **not** evidence of actual sales, stock counts, supplier terms, or replenishment history. Do not synthesize daily sales from catalog prices or public availability. It must not be used to claim forecast accuracy or to drive purchase orders.

The eMarket merchant analytics and backtesting features require real, dated order-item sales. Replenishment also requires verified stock and supplier/lead-time data. Those inputs must come from the merchant's authorized exports or integrations.

No data has been inserted into any tenant, branch, inventory table, or production database.

## Sources

- [All vegetables and fruit](https://batmansanalmarket.com/collections/meyve-sebze)
- [Fruit collection](https://batmansanalmarket.com/collections/meyveler)
- [Beverages](https://batmansanalmarket.com/collections/icecekler)
- [Personal care and health](https://batmansanalmarket.com/collections/kisisel-bakim-saglik)
- [Store homepage](https://batmansanalmarket.com/)

The public pages were observed through search-indexed page snapshots around 2026-12-22/23. Recheck prices and availability before any external use.
