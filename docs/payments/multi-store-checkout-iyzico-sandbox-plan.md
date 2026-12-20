# Multi-Store Checkout — iyzico Sandbox Acceptance Plan

## Scope

Validate one customer checkout containing products from two or three active stores, with one iyzico payment and a separate marketplace split for every basket item.

This checklist is a release gate. A green build is not evidence that iyzico accepted the marketplace split or that seller payouts are correct.

## Required sandbox setup

- The iyzico test merchant account must be enabled for the Marketplace product (not only standard checkout).
- At least two test sub-merchants must be registered under the same marketplace merchant account.
- Each test store in Pazora must have its own successful `IyzicoSubMerchantKey` and `IyzicoSubMerchantStatus = SUCCESS`.
- Use the iyzico sandbox API key/secret and sandbox base URL only.
- Use disposable products, branches, inventory lots, customer identity data, and delivery addresses.
- Never copy production credentials or real customer identity data into test runs.

## Test matrix

| ID | Scenario | Expected result |
|---|---|---|
| MS-01 | One store, one item | Existing single-store checkout remains compatible. |
| MS-02 | Two stores, one item each | One checkout/payment; two store orders share the same CheckoutId. |
| MS-03 | Three stores, different commission rates | Every basket item uses its owning store's SubMerchantKey and calculated SubMerchantPrice. |
| MS-04 | Shipping fee for each store | Each shipping line is assigned to the matching store's sub-merchant; basket item prices sum exactly to payment price. |
| MS-05 | Same currency across stores | Checkout can initialize and the returned BasketId equals CheckoutId. |
| MS-06 | Mixed currencies | Checkout is rejected before calling iyzico. |
| MS-07 | One inactive/unapproved/unconfigured sub-merchant | Checkout is rejected before payment initialization; no store inventory remains reserved. |
| MS-08 | Insufficient stock at any store | Entire order creation transaction rolls back; no partial child orders or stock deductions remain. |
| MS-09 | iyzico initialization failure | Payment is marked failed and all child-order stock reservations are released. |
| MS-10 | iyzico initialization response unknown | Payment remains reconcilable; stock is not released while the provider outcome is unknown. |
| MS-11 | Payment succeeds / fraudStatus 1 | All child orders become paid; one payment is recorded; commission ledger entries are recorded per store. |
| MS-12 | Payment pending / fraudStatus 0 | No child order is marked paid and no stock is released until the final provider result is known. |
| MS-13 | Payment rejected / fraudStatus -1 | All child orders remain unpaid and all stock reservations are released exactly once. |
| MS-14 | Expired checkout later confirmed successful | The worker verifies ConversationId and CheckoutId, then confirms the complete checkout once. |
| MS-15 | Partial refund for one store item | Refund uses the exact iyzico PaymentTransactionId; only that item/store's refundable balance and commission reversal are affected. |
| MS-16 | Two partial refunds submitted concurrently for one item | Serializable reservation prevents the total refunds from exceeding the item's remaining PaidPrice or commission. |
| MS-17 | Refund response unknown | Refund remains PendingReconciliation and the reserved amount cannot be reused until reconciled. |
| MS-18 | Customer order history | Customer sees one checkout group with the combined total and store count. |
| MS-19 | Seller order history and dashboards | Each seller sees only its own child order and store-specific financial recognition. |
| MS-20 | Settlement CSV import | Each payment transaction matches the persisted item transaction; unmatched/discrepant rows remain visible for reconciliation. |

## Marketplace payout lifecycle — separate release gate

iyzico Marketplace has a separate approval stage after payment. Funds are not considered transferred to sub-merchants merely because the customer payment succeeded. Before production, Pazora must implement and test the appropriate item-level approve/disapprove workflow using the persisted `PaymentTransactionId`, with an explicit business rule for when an order/item is eligible (for example, after delivery and any configured dispute window).

Do not manually approve sandbox transactions as a substitute for implementing the production lifecycle.

## Evidence to retain

For each run, record:

- Test ID, date, sandbox environment, and anonymized checkout/payment IDs.
- Number of child orders and stores.
- Basket total, each item price, each sub-merchant key suffix (never the full key), and each sub-merchant price.
- iyzico status, fraud status, BasketId, ConversationId, and item PaymentTransactionIds.
- Internal order/payment statuses, inventory before/after, and per-store ledger amounts.
- Refund request/response IDs and remaining refundable balance.
- Settlement reconciliation result.

## Exit criteria

- All applicable scenarios pass in sandbox.
- No duplicate payment, stock release, ledger recognition, or refund occurs under retries/concurrency.
- Marketplace approval/disapproval lifecycle is implemented and tested.
- Backend and frontend CI are green on the exact commits intended for release.
- Database migration is tested against a disposable database and reviewed before production rollout.
- Production deployment and migration require a separate explicit release approval.
