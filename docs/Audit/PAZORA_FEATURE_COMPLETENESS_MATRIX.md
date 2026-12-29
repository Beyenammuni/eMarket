# Pazora | Workflow evidence

Status describes the inspected default branches plus local audit patches. **Partial** means substantive code with incomplete execution evidence or an unfinished step. **API only** means no matching web consumer located. **Not found** means no implementation identified in the two snapshots. **Incorrect** identifies a confirmed path limitation. No merchant journey earned complete-and-tested status without authenticated end-to-end evidence. No UI-only button is asserted solely from text search. See [all routes](routes.csv), [mapped API declarations](endpoints.csv), [TSX inventory](components.csv) and [test cases](tests.csv). Source prefixes follow the [audit](PAZORA_FULL_SYSTEM_AUDIT.md).

## Customer

|Workflow|Status|Evidence and remaining check|
|---|---|---|
|Registration, login, recovery|Partial|W/routes/AppRoutes.tsx:97–100 and A/Endpoints/Auth/AuthEndpoints.cs:18–26. Public pages rendered. Verify email delivery, reset consumption, expiry and session invalidation.|
|Profile, address book and default|Partial|Routes:129–131, A/Endpoints/Auth/UserAddressesEndpoints.cs:12–20. Verify owner edits and address snapshot after checkout.|
|Discovery, category, search and filters|Partial|Routes:117–120, W/api/products.api.ts and categories.api.ts. Verify filtered page boundaries, currency, empty and error states.|
|Details, variants, media and availability|Partial|CustomerProductDetailsPage and ProductInventoryAvailabilitySqlServerTests. Verify variant image changes and stock freshness after reservation.|
|Cart options and totals|Partial|W/context/CartContext.tsx:74–250, 19 CartTests. Verify option price snapshots, concurrent cart changes and per-seller discounts.|
|Checkout and split order|Partial|W/Pages/payment/CheckoutPage.tsx:312–403,746–747 and CreateOrderCommandHandler.cs:88–128,207–390. Exercise address, shipping failures and retry after partial network response.|
|Payment and pending result|Partial|Routes:124–125, W/Pages/customer/PaymentResultPage.tsx:24–62. Server polling exists. Require approved, declined, uncertain, delayed and duplicate sandbox results.|
|History, tracking, cancellation|Partial|Routes:126 and OrderEndpoints.cs:25–81, SQL cancellation lifecycle. Verify timeline and post-payment cancellation amounts.|
|Physical returns and refund requests|Not found for end-to-end returns|Admin refunds exist. No dedicated return authorization, inspection, disposition and customer-visible closure flow demonstrated.|
|Reviews and notifications|Partial|A/Endpoints/Catalog/Products/ProductEndpoints.cs:106–116, ProductReviewTests and Notifications/NotificationsEndpoint.cs. Verify eligibility, duplicate handling and reconnect delivery.|
|Support tickets and escalation|Not found|No matching customer ticket route or complete case lifecycle in mapping index. Establish external support ownership if outsourced.|
|Recurring purchases and health features|Partial|Routes:121–132, SubscriptionTests, NutritionAuthorizationTests. Verify renewal, failed collection, cancellation and consent. Keep nutrition decisions independent.|

## Seller

|Workflow|Status|Evidence and remaining check|
|---|---|---|
|Application, verification and provisioning|Partial, R2|Routes:112, CreateBusinessCommandHandler.cs:124, ApproveBusinessCommandHandler.cs:58. Restart durability and provider reconciliation outstanding.|
|Stores, branches and staff|Partial|Routes:139–141,150 and Businesses endpoints. Test branch switching, revoked staff and stale active business.|
|Products, variants, pricing and media|Partial|Routes:142, 34 ProductTests. Verify full edit lifecycle including rejected media and stale writes.|
|Inventory, FEFO and write-offs|Partial|Routes:144, InventoryLotEndpoints.cs:15–372, lot authorization and migration lifecycle tests. Stress competing final-unit orders and receipt retries.|
|Fulfillment and cancellation|Partial|Routes:143 and OrderEndpoints.cs:46–81. Handler ownership checks sampled. Verify wrong-branch and stale status transitions.|
|Promotions|Partial|Routes:147 and A/Endpoints/Promotions/CreatePromotionEndpoint.cs:30. Verify stacking and timezone cutoffs on server totals.|
|Reports, export and analytics|Partial, R3|Routes:148, W/Pages/businesses/ReportsPage.tsx:18,331. Compare export to ledger and review dependency disposition.|
|Plans, entitlements and billing|Partial|Routes:151–153. SellerPlanUsageLimitsTests and SellerPlanRefundTests. Verify downgrade, invoice, suspension and renewal failure.|
|Commission and settlement|Partial|SupplierPurchaseOrderEndpoints, B2BCommissionPolicyTests and admin settlement API. Merchant payout reconciliation and disputed items remain unverified.|
|Supplier procurement|Partial|Routes:145, W/api/b2b-procurement.api.ts and SupplierPurchaseOrderEndpoints.cs. Offer, accept/reject, ETA, receipt and cancel paths exist. Require partial receipt plus retry across replicas.|
|Retail evidence imports|API only|A/Endpoints/Inventory/MerchantRetailEvidenceImportEndpoints.cs:21 and MerchantRetailEvidenceEndpoints.cs:15–80. Nine empty template files. Verify merchant mapping, deduplication and closeout separately.|
|Variant forecast|API only|A/Endpoints/Inventory/MerchantVariantDemandForecastEndpoints.cs:12. No matching Web API call found.|
|Historical accuracy|Incorrect for missing-feed interpretation, R5|W/Pages/businesses/MerchantDemandBacktestPanel.tsx:76–97 shows metrics without evidence that absent dates are real zeroes.|
|Replenishment and explanations|Partial|MerchantAiPage.tsx:153,177, MerchantReplenishmentPanel.tsx:145–218. Local R1 fix. R7 still limits default selection. Confirm locked reason, stale offer and success refresh with seller account.|
|Surplus and expiry|Partial|Routes:146 and A/Endpoints/Reports/GetMerchantSurplusOpportunitiesEndpoint.cs:224. Verify lot disposition and expiry outcome rather than counting alerts as savings.|

## Administration and delivery

|Workflow|Status|Evidence and remaining check|
|---|---|---|
|Admin and super-admin role boundaries|Partial|W/routes/AppRoutes.tsx:103–108, A/Endpoints/Admin/AssignSellerRoleEndpoint.cs:12 and three directory authorization integration tests. Require separate approved permission matrix and audit of role changes.|
|Seller verification and closure|Partial|AdminEndpoints.cs:14–28, ApproveBusinessEndpoid.cs:13 and CloseBusinessEndpoind.cs:13. Verify provider-side state and suspended sellers.|
|Catalog moderation and appeals|Not found as full workflow|Business approval does not demonstrate product review, appeal or takedown.|
|Refund and payment oversight|Partial|W/api/admin-dashboard.api.ts:317–372 and B2C/B2B refund endpoints. Require sandbox item/partial and concurrent refunds.|
|Subscription and commission administration|Partial|SellerPlanManagementEndpoints.cs:17, SellerPlanRefundEndpoints and procurement commission policy. Verify version changes against historical orders.|
|Revenue and settlement reports|Partial|W/api/admin-dashboard.api.ts:465–493 imports settlement and matches bank amounts. Reconcile independent statement totals.|
|Audit log and platform configuration|Not found as complete admin workflows|Configuration keys and domain histories exist. Verify tamper-evident access/change records, retention and operator tools.|
|Driver onboarding, fleet assignment|Not found|DeliveryDriver role exists in D/Identity/UserRole.cs:9. No driver route in AppRoutes.tsx:97–159 or dedicated assignment flow identified.|
|Delivery transition|API only for driver|OrderEndpoints.cs:66–71 and L/Sales/Orders/Commands/Deliver/DeliverCommandHandler.cs:35–36. Verify assigned driver identity, prerequisites and customer update.|
|Proof, failed delivery, redelivery|Not found|No dedicated proof or exception lifecycle identified. Decide whether an external carrier owns these functions.|

## UX coverage

The production bundle was sampled in Chromium with all remote calls blocked. Each path used a direct navigation and placeholder route identifiers. Public body text, redirect destination, horizontal overflow and uncaught page errors were recorded at 390 and 1440 pixels. This cannot validate keyboard order, contrast, screen readers, authenticated menus, file inputs or backend errors. Checkout explicitly disables submission while shipping loads or fails. The payment result retries status reads. The seller panel exposes history and service-level selectors and limits order selection. No confirmed inert control from these checks. Run every authenticated page with normal, empty, stale, forbidden, slow and unavailable responses before closure.
