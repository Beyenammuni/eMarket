# Authorized merchant research data requirements

Status: **template only — no real merchant dataset has been supplied or evaluated.**

The research workflow must keep observed sales, inventory availability, lot state, supplier receipts, and unavailable-demand observations separate. Do not infer historical stockouts from today's inventory or from zero sales.

## Minimum evaluation window

- Preferred: 180–365 consecutive days.
- Minimum exploratory window: 90 days, subject to the model's training and horizon requirements.
- Include every calendar day for every product/branch in scope, including explicit zero-sales rows.
- Preserve UTC timestamps and the merchant's original currency codes.
- Use stable pseudonymous product, branch, variant, and supplier IDs. Do not include customer names, phone numbers, addresses, payment details, or other personal data.

## Required files

The header-only CSV templates are in `docs/research/templates/`.

1. `merchant-daily-sales.csv`: one row per product/variant/branch/day. Required fields: `business_ref,branch_ref,product_ref,variant_ref,date_utc,units_sold,revenue,unit_price,currency`.
2. `merchant-availability-snapshots.csv`: append-only observations of sellable availability, ideally at every stock/lot eligibility transition and at least once daily. Required fields: `business_ref,branch_ref,product_ref,variant_ref,captured_at_utc,sellable_units,source`.
3. `merchant-lots.csv`: lot-level expiry and cost data. Required fields: `business_ref,branch_ref,product_ref,variant_ref,lot_ref,received_at_utc,expiry_date,quantity_received,quantity_remaining,reserved_quantity,unit_cost,cost_currency,storage_verified,is_blocked`.
4. `merchant-purchase-orders.csv`: supplier order and receipt events. Required fields: `business_ref,branch_ref,product_ref,supplier_ref,ordered_at_utc,received_at_utc,ordered_units,received_units,unit_cost,currency,minimum_order_quantity,order_multiple_units`.
5. `merchant-unavailable-demand.csv` (strongly recommended): failed or partially fulfilled demand attempts. Required fields: `business_ref,branch_ref,product_ref,variant_ref,occurred_at_utc,requested_units,fulfilled_units,unavailable_units,reason`.

## Stockout censoring rules

- A product-day is censored if sellable availability is zero for any interval during that day. If the snapshot history cannot establish the state for the full day, mark it **unknown**, not uncensored.
- Missing sales rows are unknown unless the source explicitly confirms a zero-sales day.
- Unavailable-demand observations are direct evidence only for the attempted quantities captured; they do not represent all latent demand.
- Do not replace unknown lost demand with zero.
- Compare methods on identical chronological holdout windows. Report censored and unknown coverage separately.
- Any estimated latent demand must include assumptions and sensitivity ranges. Do not present a point estimate as observed truth.

## Cost and markdown safeguards

- Lot cost must be linked to the exact lot and currency.
- Do not compare costs and selling prices across currencies without a verified FX rate and timestamp.
- The maximum safe markdown is only a cost-plus-margin floor. It is not an optimized discount or proof that the markdown will sell the units.
- Expired or storage-unverified lots must not receive sale/markdown recommendations.

## Authorization and handling

Provide only data the merchant has authorized for research use. Pseudonymize business, branch, product, variant, and supplier references before export. Keep source exports separate from synthetic datasets and record the export date, scope, timezone, currency, and authorization/provenance statement.
