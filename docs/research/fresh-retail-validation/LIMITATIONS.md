# Research Limitations

## Dataset scope

FreshRetailNet-50K is an external fresh-retail dataset. It is not Pazora merchant data and must not be represented as such.

## What it can support

Subject to schema verification, it can support research into:
- Hourly observed sales.
- Stockout-aware demand estimation.
- Demand censoring and recovery.
- Contextual demand signals such as promotions, weather, and calendar features.

## What it does not establish

This dataset does not by itself validate:
- Lot-level expiry and FEFO decisions.
- Supplier lead times.
- Minimum order quantities.
- Purchase order execution.
- Actual replenishment costs.
- Turkish merchant behavior.
- Pazora production forecast accuracy.
- Commercial waste reduction or revenue improvement.

## Ground-truth limitation

Demand during a real stockout is not directly observed. Any evaluation must distinguish between:
- Naturally stockout-affected observations.
- Non-stockout observations used as reference data.
- Artificially masked observations used in controlled tests.

Results from artificial masking must not be presented as direct proof of accuracy on naturally censored demand.

## External validity

The dataset originates from a different retail environment and geography. Performance may not transfer to Turkish stores, different product mixes, or different replenishment operations.

## Production boundary

No production model, API, database schema, or merchant workflow is changed by this research track unless a separate implementation decision is made and reviewed.
