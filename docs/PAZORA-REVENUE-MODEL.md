# Pazora Revenue Model and Monetization Architecture

## Purpose

This document extends the existing eMarket monetization implementation into one coherent revenue model for Pazora as a B2B2C commerce platform. It is a design and implementation contract; it does not claim that unimplemented B2B purchasing, logistics, or analytics billing already exists.

## 1. Revenue streams and implementation status

| Stream | How Pazora earns | Current repository status | Next implementation |
|---|---|---|---|
| B2C marketplace commission | Commission on successful consumer orders sold by a store | Existing `Business.PlatformCommissionRate`, `Payment.PlatformCommissionRate`, `PlatformCommissionAmount`, `SellerAmount`, and iyzico sub-merchant checkout | Preserve; ensure refunds/reversals and consolidated platform revenue reporting |
| Store Pro subscription | Recurring or period-based fee for seller control-panel features | Existing `SellerPlan`, `SellerPlanSubscription`, `SellerPlanPayment`, iyzico checkout callback, and feature gates | Improve plan catalogue, entitlement lifecycle, renewal/expiry handling, payment history and revenue reporting. Do not duplicate subscription infrastructure |
| B2B supplier-to-store commission | Commission on a completed and paid purchase order between a store and supplier | Not implemented as a transaction: `ProducerSupplyOffer` is only a verified capacity/price/lead-time offer | Build supplier purchase orders, order confirmation, receipt, payment/settlement and commission snapshots before recognizing revenue |
| Logistics services | Explicit service fee for delivery, storage, or handling actually provided | Not implemented as a logistics service | Add only when an operational service/provider, service order, pricing and fulfillment evidence exist |
| Advanced analytics | Higher subscription tier or add-on for forecasting, optimization and multi-branch analytics | Existing seller-plan feature gating can support feature entitlements; no separate analytics billing stream is proven | Prefer plan features/add-ons over a second subscription engine; activate paid add-ons only after the advanced capability is delivered |

## 2. Existing code that must be reused

### B2C

- `Business.PlatformCommissionRate` is the store's current commission setting (default currently 10%).
- `CreatePaymentCommandHandler` snapshots that rate into `Payment`.
- `Payment` calculates `PlatformCommissionAmount` and `SellerAmount`.
- iyzico checkout uses the store's sub-merchant key and commission rate.
- Existing advanced-sales and store-performance reports read successful payments and expose sales, commission and seller net.

Do not create a second B2C commission calculator. Preserve the rate snapshot on each payment so changing a store's future rate does not rewrite historical transactions.

### Pro subscription

- `SellerPlan` owns the plan price, currency, duration and active state.
- `SellerPlanSubscription` owns the business entitlement period and status.
- `SellerPlanPayment` owns the checkout/payment record.
- `SellerPlanFeature` plus `SellerPlanFeatureService` gates Pro functionality.

Do not model Pro payments as B2C sales or charge marketplace commission on a subscription payment. Subscription income is a separate revenue category. Verify the actual provider payment before activating an entitlement. The current seller-plan flow is a period-based checkout; do not market it as automatic recurring billing until provider-side recurring billing and renewal handling are implemented and tested.

## 3. B2B commission: the missing transaction layer

A `ProducerSupplyOffer` is not a sale. It describes a supplier's proposed capacity, unit price, currency and lead time. Creating or verifying an offer must never create revenue.

The B2B lifecycle must be:

1. Supplier publishes or updates a verified offer.
2. A store creates a purchase order referencing the offer and supplier.
3. Supplier accepts, partially accepts or rejects the order.
4. The supplier fulfills the order and the store records received quantities (including lot/expiry details where applicable).
5. Payment is verified and the order reaches the commission-eligible completed state.
6. Pazora records its B2B commission and the supplier's net payable amount.
7. Cancellation, partial receipt, refund or dispute creates an auditable reversal/adjustment rather than deleting the original financial record.

The B2B purchase order must be distinct from the consumer `Order` aggregate. This avoids mixing supplier procurement with customer checkout and supports separate terms, minimum order quantities, partial delivery, invoice references and settlement.

### B2B commission policy

- A separate B2B commission policy is required; do not reuse `Business.PlatformCommissionRate` blindly because that field currently describes the store's B2C marketplace commission.
- The policy should support an effective-dated default and optional negotiated override for a supplier or supplier/store relationship.
- Snapshot the selected policy ID, rate, currency, eligible base amount and calculated commission on the purchase order/payment.
- Calculate commission only on the agreed eligible merchandise amount. Shipping, tax, deposits, discounts and refunds must be explicitly classified in the policy; never silently include them.
- Enforce non-negative amounts and a documented rounding rule.
- Make payment confirmation and commission recognition idempotent.
- Keep gross merchandise value (GMV), supplier payable, platform commission, tax and payment-provider fees as separate values.

No B2B percentage is prescribed here. It must be a commercial decision and configurable without a code deployment.

## 4. One platform revenue ledger

After the underlying transactions exist, consolidate recognized platform income into an append-only ledger. Suggested categories:

- `B2CMarketplaceCommission`
- `B2BSupplierCommission`
- `SellerProSubscription`
- `LogisticsServiceFee`
- `AdvancedAnalyticsSubscription`

Each ledger entry should contain at least:

- unique ID;
- revenue category;
- source type and source ID (unique idempotency key);
- business/supplier ID where applicable;
- gross transaction amount and currency;
- platform revenue amount and currency;
- effective commission rate where applicable;
- status (pending, recognized, reversed);
- created/recognized timestamps;
- optional original-entry reference for reversals.

Ledger entries are financial records: do not update/delete recognized entries to hide history. Refunds and corrections append compensating entries. A unique constraint on source type + source ID + revenue category prevents duplicate recognition from repeated callbacks.

Do not add unrelated currencies together in totals. Reports must group by currency and distinguish:
- GMV (total value traded);
- gross platform revenue;
- refunds/reversals;
- net platform revenue;
- payment-provider fees and taxes (where available);
- supplier/store payable amounts.

A ledger entry is not proof that money was settled into Pazora's bank account. Settlement reconciliation is a separate concern.

## 5. Logistics and analytics monetization

### Logistics

Only charge a logistics fee when Pazora or a contracted provider actually supplies the service. Keep logistics price separate from merchandise commission, record who performs the service, service status, provider cost and customer/store charge, and support cancellation/refund. Existing store-defined delivery fees are not automatically Pazora revenue.

### Advanced analytics

Use the existing seller-plan feature entitlement model. Possible feature codes can be introduced after the actual capabilities are implemented, for example:
- demand forecast and confidence intervals;
- multi-branch replenishment optimization;
- supplier comparison and purchasing recommendations;
- advanced performance and waste/expiry analytics.

Offer these as a higher plan or explicitly priced add-on. Avoid charging twice for a feature already included in Pro. Do not sell model accuracy or predictive capabilities before they have been backtested and validated.

## 6. Revenue dashboard requirements

An Admin/SuperAdmin revenue dashboard should show:

- revenue by category and currency;
- B2C GMV, B2C commission and seller net;
- B2B purchase volume, B2B commission and supplier payable;
- Pro plan sales, active subscriptions, renewals, expirations and failed payments;
- logistics fees and provider costs (only when implemented);
- analytics add-on revenue (only when implemented);
- refunds, reversals and net revenue;
- transaction-level drill-down and exportable audit history.

Store users should see only their own sales, fees, payouts and plan billing. Supplier users should see only their own purchase orders, fees and settlements. Platform-wide financial totals must be restricted to authorized administrative roles.

## 7. Delivery sequence

### Phase A — preserve and clarify current monetization
- Keep existing B2C commission and seller-plan checkout.
- Add tests for commission snapshots, successful-payment idempotency, failed payments and refund/reversal behavior.
- Improve plan/feature lifecycle and make the recurring-billing limitation explicit.

### Phase B — implement B2B commerce and commission
- Supplier/store purchase-order aggregate and line items.
- Offer reference and immutable price/quantity snapshots.
- Acceptance, partial fulfillment, receipt and cancellation.
- B2B payment/settlement integration with iyzico only after the supported marketplace payment flow is confirmed.
- Separate B2B commission policy and idempotent commission recognition.
- SQL Server integration tests for the complete B2B lifecycle.

### Phase C — platform revenue ledger and reporting
- Append-only revenue ledger.
- Connect successful B2C commissions and verified Pro subscription payments.
- Connect B2B commission when Phase B is complete.
- Add reversal entries and Admin/SuperAdmin reports.
- Reconcile provider fees, refunds and settlements.

### Phase D — new paid services
- Add logistics fee records only after fulfillment operations exist.
- Add advanced analytics plans/add-ons only after those features are delivered and validated.

## 8. Critical marketplace/payment constraints

- The current production-readiness notes identify that a consumer cart may contain products from multiple businesses while the existing order does not persist a BusinessId. Resolve the vendor-order boundary before expanding multi-seller checkout or assuming one payment can safely settle multiple sellers.
- Keep consumer checkout, supplier purchase orders and seller subscriptions as separate business/payment flows.
- Confirm the payment provider's current marketplace split, refund and settlement capabilities before promising automatic B2B commission deduction.
- Do not treat a commission calculation as collected revenue until payment verification and settlement state are represented.
- Never expose one tenant's financial data to another tenant.

## 9. Definition of done

Pazora's revenue system is operationally complete only when each active revenue stream has:
1. a defined commercial policy;
2. a persisted source transaction;
3. verified payment or fulfillment evidence as appropriate;
4. an immutable, idempotent revenue record;
5. cancellation/refund/reversal handling;
6. tenant-scoped views and authorized platform reporting;
7. SQL Server integration tests and reconciliation evidence.

Until then, mark the stream as planned or partially implemented rather than active revenue.

## 10. First B2B procurement implementation slice

The implementation branch `feature/pazora-b2b-purchase-orders` adds the first supplier-to-store purchase-order vertical slice:

- A dedicated `SupplierPurchaseOrder` aggregate, separate from consumer `Order`.
- Commercial snapshots for supplier price, currency, quantity and B2B commission rate.
- Supplier accept/reject lifecycle.
- Buyer-side receipt into the destination branch using a real `InventoryLot` and `BranchInventory` record. The lot remains unverified until the seller verifies its storage conditions through the existing inventory workflow.
- Partial receipt tracking; commission and supplier payable calculations are based on received merchandise quantity, not merely the submitted offer.
- Purchase-order reads scoped to the buyer/supplier business.
- Serializable capacity checks against outstanding submitted, accepted and partially received purchase orders for the same offer.

The B2B commission rate is deliberately not hard-coded. Admin/SuperAdmin can manage the active version through `GET/PUT /api/admin/marketplace/b2b-commission-policy`. Each update deactivates the prior version and appends a new policy version with the administrator and effective timestamp. Until a policy is configured, new B2B purchase orders are not accepted. Each purchase order snapshots both the policy ID and rate so later policy changes do not rewrite historical orders.

**Important payment boundary:** this first slice calculates the commission amount on received goods, but it does not yet collect B2B payment or recognize commission as earned revenue. Payment confirmation is a separate state transition and must be connected to a verified provider callback before the amount can enter the platform revenue ledger. No supplier payment or platform commission is claimed as collected by this slice.


## 11. Unified platform revenue ledger — first implementation

Branch `feature/pazora-unified-revenue-ledger` introduces an append-only `PlatformRevenueLedgerEntries` table.

### Recognized revenue currently posted
- **B2C marketplace commission:** posted only after the existing iyzico order checkout is provider-verified and the order/payment are marked successful. The ledger stores the payment's commission snapshot, gross amount, currency, business, provider and provider payment reference.
- **Seller Pro plan:** posted only after the existing iyzico seller-plan checkout is verified and the subscription is activated. The full plan payment is categorized as subscription income; no B2C marketplace commission is applied to it.

Both posting paths use stable idempotency keys and a unique database index. The revenue entry is added to the same EF Core unit of work as the successful payment/entitlement update, so an ordinary database save cannot persist one without the other.

### Reversals
The ledger domain supports a separate compensating reversal entry linked to its original recognition. Recognized entries are not edited or deleted. This is the accounting primitive for partial/full refunds; it is not, by itself, proof that the provider refund was executed.

### Admin reporting
- `GET /api/admin/revenue/summary?fromUtc=...&toUtc=...`
- Admin/SuperAdmin only.
- UTC range limited to 366 days.
- Totals are grouped by category and currency; currencies are never combined.
- The response distinguishes gross transaction value, recognized platform revenue, reversals and net recognized revenue.

### Remaining payment/reconciliation boundary
- **B2B:** the purchase-order flow calculates commission on received merchandise, but no verified B2B payment checkout has been connected yet. Therefore B2B commission is not posted as recognized revenue.
- **Refund execution:** the B2B purchase-order refund path is added in section 13 and is limited to the one-product B2B basket. B2C multi-item refunds still require persisted iyzico per-item `paymentTransactionId` values and per-item refundable balances; do not use payment-level Refund V2 for those baskets.
- **Settlement:** a ledger recognition is not bank settlement. Provider settlement reports, iyzico fees, chargebacks and bank reconciliation are not yet imported.
- **Automatic recurring Pro billing:** the current flow is a verified period-based checkout, not automatic card-on-file recurring billing.

This slice establishes a single reliable revenue record for the two currently live income paths. It deliberately does not manufacture B2B income, refund completion, provider fees or settlement data.


## 12. B2B iyzico checkout

Branch `feature/pazora-b2b-iyzico-checkout` adds the first provider-verified B2B payment path:

1. Buyer can request checkout only for a fully received, unpaid supplier purchase order.
2. The supplier must have an active iyzico sub-merchant account (`IyzicoSubMerchantStatus = SUCCESS`).
3. Checkout uses the supplier's sub-merchant key and the commission-rate snapshot already stored on the purchase order.
4. The basket contains the single received product line. The buyer's verified account identity and business billing/contact details are used to initialize iyzico checkout.
5. The callback re-retrieves the checkout from iyzico and verifies payment ID, conversation ID, purchase-order basket ID, amount, paid amount and currency.
6. In one serializable SQL transaction, the payment is marked successful, the purchase order is marked paid, and B2B commission is posted to the revenue ledger using the purchase order's received amount and commission snapshot.

Required configuration:
- `Payments:B2BPurchaseOrderCallbackUrl` — absolute HTTPS API callback URL (HTTP only when explicitly allowed in Development).
- `Payments:B2BPurchaseOrderReturnUrl` — frontend page that receives the final `paymentStatus` and `purchaseOrderId` query parameters.

Routes:
- `POST /api/b2b/purchase-orders/{purchaseOrderId}/checkout`
- `POST /api/payments/b2b-purchase-orders/checkout-callback` (provider callback)

This path is **pay-after-full-receipt** to match the existing purchase-order domain rule. A pending/successful payment attempt blocks a second checkout; failed attempts can be retried. It does not yet implement refunds, chargebacks, provider settlement reconciliation, or supplier payout reports. A successful iyzico checkout is provider-confirmed payment, but settlement-to-bank remains a separate reconciliation state.


## 13. B2B refunds — single-item purchase orders only

Branch `feature/pazora-b2b-refunds` adds an Admin/SuperAdmin-only refund endpoint for B2B supplier purchase orders:

- `POST /api/admin/b2b/purchase-orders/{purchaseOrderId}/refund`
- Request: `{ amount, idempotencyKey }`, where `idempotencyKey` must be a GUID and is reused for any retry of the same request.
- Uses iyzico amount-based Refund V2 only for the B2B purchase-order basket, which contains exactly one product line.
- A durable pending refund is stored before contacting iyzico. The pending amount and proportional commission reversal reserve both balances under a serializable transaction.
- Repeated requests with the same idempotency key return the existing refund state and do not issue a second provider request.
- On provider-confirmed success, a separate reversal entry is appended to the revenue ledger; the original revenue recognition is never edited or deleted.
- A provider timeout/unknown result remains PendingReconciliation and reserves the amount. It must be reconciled in iyzico before any retry; do not create a new idempotency key for the same uncertain refund.

Limitations:
- This endpoint is not a general B2C refund system. Multi-item consumer orders require per-item `paymentTransactionId` storage and refund balances first.
- Seller Pro subscription refunds are not yet connected to this endpoint.
- The refund API is admin-only; a dedicated admin refund review screen and refund history UI remain to be added.
- Refund confirmation is not bank settlement. Chargeback, provider fee and bank settlement reconciliation remain open.

## Delivery status after the B2B checkout/refund implementation

- **B2C marketplace commission:** existing payment commission snapshots are retained; confirmed B2C revenue is posted to the unified ledger.
- **Seller Pro subscription revenue:** confirmed Seller Pro payments are posted as a separate ledger category; this does not imply automatic recurring billing.
- **B2B supplier commission:** purchase orders, full-receipt checkout, commission-rate snapshots, provider verification and B2B ledger posting are implemented.
- **B2B refunds:** an admin-only iyzico Refund V2 workflow records pending/succeeded/failed attempts, reserves amounts, prevents over-refunds and posts a compensating ledger entry only after provider-confirmed success.
- **Administration:** the revenue summary endpoint and dashboard report gross revenue, reversals and net revenue by category and currency.

The following are deliberately **not represented as completed**: multi-item B2C refunds, Seller Pro subscription refunds, refund review/history UI, iyzico bank-settlement reconciliation, provider-fee/chargeback accounting, and live merchant-account payment/refund verification. B2C multi-item refunds require durable per-item paymentTransactionId and refundable-balance records before they can be safely enabled. Provider payment confirmation must not be treated as proof of bank settlement.

Pro procurement analytics are derived from persisted supplier purchase orders and received spend, grouped by currency. They are operational reporting, not a trained or backtested forecasting model.
The SQL Server integration test also compares the runtime EF model with the committed migration snapshot and fails with the pending operation types if they diverge.
The migration consistency assertion reports affected tables, columns, constraints and indexes to make schema drift actionable.


## Supplier purchase-order receiving contract

- `POST /api/b2b/purchase-orders/{purchaseOrderId}/receive?buyerBusinessId={businessId}` records one delivery against an accepted purchase order.
- Every receipt request must include an `Idempotency-Key` header (1–120 characters). Reuse the same key only when retrying the exact same receipt operation; do not generate a new key for a network retry.
- A retry with the same key and identical quantity, lot code, expiry date, and storage condition returns the current purchase-order state without adding stock or creating another lot. The response includes `Idempotent-Replay: true`.
- Reusing a key with a different payload returns HTTP 409. Each distinct partial delivery must use a new key and its own lot code.
- Each accepted receipt is persisted as immutable `SupplierPurchaseOrderReceipt` history linked to the created `InventoryLot`.
- `GET /api/b2b/purchase-orders/{purchaseOrderId}/receipts?businessId={businessId}` returns receipt history to an authorized buyer or supplier business.


## Supplier ETA commitments and delivery reliability

- Purchase orders snapshot an estimated arrival from the verified offer's `LeadTimeDays`. This estimate is not a supplier-confirmed promise.
- After accepting an order, the supplier can confirm or revise its committed ETA:
  - `PUT /api/seller/b2b/purchase-orders/{purchaseOrderId}/eta?supplierBusinessId={businessId}`
  - Body: `{ "committedArrivalAtUtc": "2026-12-31T12:00:00Z", "reason": "Carrier rescheduled" }`
- ETA changes are append-only and include revision number, previous commitment, new commitment, acting user, timestamp, and optional reason.
- Authorized buyer/supplier users can read history:
  - `GET /api/b2b/purchase-orders/{purchaseOrderId}/eta-history?businessId={businessId}`
- Pro supplier reliability analytics:
  - `GET /api/seller/b2b/procurement/supplier-reliability?businessId={businessId}&lookbackDays=365`
  - Uses completed purchase orders and the first supplier commitment (revision 1), reports ETA coverage and observed on-time completion metrics, and marks samples below three completed orders as insufficient history.
- Replenishment calculations include only accepted/partially received inbound quantities with a future ETA inside the candidate supplier's lead-time horizon. The unified planning workflow uses its selected planning horizon. Overdue and out-of-horizon inbound quantities are not treated as available stock.


## Explicit supplier branch serviceability

- Suppliers manage the destination branches for each offer:
  - `PUT /api/seller/producers/offers/{offerId}/branch-coverage`
  - Body: `{ "businessId": "{supplierBusinessId}", "branchId": "{buyerBranchId}", "isServiceable": true }`
- The supplier must be authorized for the offer's business. The destination branch must be active and owned by an approved active buyer business.
- `GET /api/seller/producers/offers?businessId={supplierBusinessId}` returns each offer's active `serviceableBranchIds`.
- Buyers discover only eligible offers for a selected destination branch through `GET /api/b2b/supply-offers?businessId={buyerBusinessId}&branchId={branchId}`.
- B2B purchase-order creation rejects offers without active coverage for the selected destination branch. Replenishment and unified procurement use the same explicit coverage boundary; `IsLocal` alone never implies serviceability.


## Variant-aware expiry and markdown guardrails

- `GET /api/seller/inventory/expiry-waste-opportunities?businessId={businessId}&branchId={branchId}&maximumExpiryHorizonDays=30&minimumMarginPercent=0` now evaluates variant lots independently.
- Variant demand requires 30 complete calendar-day observations backed by reconciled closeouts matching the same branch and business date. Missing days are not treated as zero.
- FEFO depletion is isolated by product + variant. Inactive variants are not eligible for markdown; complete zero-sales windows and incomplete windows have distinct statuses.
- Variant price is paired with the product currency and the lot's recorded unit cost. The response includes `variantId`, `VariantLotsAnalyzed`, and `VariantLotsWithoutCompleteSalesHistory`.
- The markdown remains a gross-margin-preserving maximum discount ceiling. It does not estimate elasticity, choose an optimal discount, or prove reduced waste. Base product lots for products with variants remain excluded pending a reliable variant-demand mapping.
