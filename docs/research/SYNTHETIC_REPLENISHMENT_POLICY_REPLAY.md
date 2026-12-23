# Synthetic replenishment policy replay

**Status:** implementation proposal in PR; all outputs are synthetic scenario results.

## Scope

`SyntheticReplenishmentPolicyReplay` replays a continuous-review `(s, S)` policy against the latent-demand series in a V2 synthetic dataset. It is deliberately separate from the V2 generator's fixed daily replenishment assumption.

For each product/variant and each day:

1. Receive purchase orders whose simulated lead time has elapsed. An order placed on day `t` with lead time `L` is received at the start of day `t + L`, before that day's replenishment decision and demand fulfilment.
2. Compute inventory position as on-hand stock plus outstanding pipeline.
3. If inventory position is at or below the reorder point, place an order toward the order-up-to level.
4. Cap each purchase order at the configured supplier capacity and record any unfilled order quantity as supplier-capacity shortfall.
5. Fulfil demand from on-hand inventory and record lost sales. No future demand is used to make the order decision.

The reorder point is `ceil(forecast daily demand × lead time + safety stock)`. The order-up-to level is `ceil(forecast daily demand × (lead time + review period) + safety stock)`. The forecast is an explicit input fixed before replay; it is not estimated from the held-out latent-demand series. `DemandMultiplier` changes the simulated environment while leaving the policy forecast unchanged, allowing controlled demand-misspecification scenarios.

## Reported metrics

- Fill rate = fulfilled units / latent demand units.
- Lost sales and stockout days.
- Average and ending on-hand inventory.
- Orders placed and units ordered.
- Supplier-capacity shortfall, reported separately from lost sales.
- Holding cost = sum of end-of-day on-hand units × configured per-unit daily holding cost.
- Outstanding pipeline units at the end of the replay horizon.

The evaluator rejects non-synthetic datasets and non-contiguous product-day series; missing days are not silently imputed.

## Interpretation limits

This replay is an explicitly synthetic policy experiment, not evidence of retailer performance. The latent demand is visible to the evaluator only as the simulated environment outcome; the policy receives only the configured forecast. Supplier lead time is deterministic, capacity is a per-order limit, and the policy is a simple `(s, S)` rule. The current model does not represent stochastic delivery delays, supplier calendars, minimum order quantities, order costs, perishability, substitutions, returns, or multi-echelon inventory.

For real-world validation, replace the synthetic demand series with authorized, time-stamped sales and inventory/receipt data, reconstruct historical inventory position and purchase-order arrival dates, and run the same policy replay strictly out of sample.


## 7. Controlled replenishment policy comparison

The ResearchCatalog comparison runner replays a single immutable V2 demand dataset through multiple named configurations. The included matrix compares:
- No replenishment (zero-order baseline).
- Fixed order quantity `(s, Q)` baseline.
- Order-up-to `(s, S)` policy.
- Longer supplier lead time.
- Higher initial inventory.
- Demand surge while holding the policy forecast fixed.
- Constrained supplier capacity.

Every policy sees the same latent-demand sequence for each comparison. The demand multiplier changes the environment, not the configured forecast. The evaluator reports fill rate, lost sales, stockout days, average/ending on-hand inventory, purchase orders, units ordered, supplier-capacity shortfall, holding cost, and outstanding pipeline.

The comparison is a deterministic replay of synthetic inputs. It is suitable for checking code behavior and sensitivity, not for claiming optimality or commercial benefit. A fair real-data evaluation must freeze the policy configurations before the holdout period and replay actual demand and receipt history chronologically.
