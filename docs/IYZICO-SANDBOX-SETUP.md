# iyzico Sandbox configuration for Pazora

## Account reference

- Sandbox merchant ID: `3435687`
- Merchant ID is a dashboard/account reference. The .NET SDK authenticates API calls with the API key and secret key; do not send the merchant ID as a substitute for either credential.
- Use the **API Anahtarları** pair for server-side API integration. Do not use the separate Cep POS credentials unless a specific Cep POS integration is intentionally implemented.

## ASP.NET Core user secrets / environment

Configure the API process using secret storage (User Secrets locally, deployment secrets in hosting):

```text
Payments__Provider=Iyzico
Payments__Iyzico__ApiKey=<Sandbox API Anahtarı>
Payments__Iyzico__SecretKey=<Sandbox Güvenlik Anahtarı>
Payments__Iyzico__BaseUrl=https://sandbox-api.iyzipay.com
```

Do not commit API keys, secret keys, card data, TCKN, tax numbers, or IBANs to the repository.

The sandbox API base URL is `https://sandbox-api.iyzipay.com`. Production uses a different base URL and production credentials; do not switch the base URL alone. Keep the complete production cutover behind a separately reviewed deployment configuration.

## Seller Pro subscription checkout

Seller-plan checkout uses a separate iyzico Checkout Form callback. Configure these values for the API host; the production JSON intentionally leaves the public URLs blank so the service cannot silently redirect to localhost or the API host:

```text
Payments__SellerPlanCallbackUrl=https://<public-api-host>/api/payments/seller-plans/checkout-callback
Payments__SellerPlanReturnUrl=https://<public-frontend-host>/seller-plans
Payments__AllowedReturnHosts__0=<public-frontend-host>
```

- The callback URL must be publicly reachable over HTTPS.
- The return URL must be an absolute HTTPS URL in Production.
- The return URL hostname must match an entry in `Payments:AllowedReturnHosts`.
- Use the frontend hostname only in `AllowedReturnHosts`; the callback URL uses the API hostname.
- Keep the iyzico API key, secret key, and production BaseUrl in deployment secret/configuration storage.

After checkout, the API retrieves the token directly from iyzico and verifies payment status, conversation ID, basket ID, price, paid price, and currency before marking the payment paid and activating the subscription. The callback redirects to the seller plans page with the associated business ID; the page then reloads the current subscription from the API. A browser return URL alone never activates a plan.


## Marketplace activation

A Sandbox account must be enabled by iyzico as a Marketplace account. A normal Sandbox merchant account is not sufficient for:

1. Submerchant onboarding (`POST /onboarding/submerchant`).
2. Marketplace split payment (each basket item includes `subMerchantKey` and `subMerchantPrice`).
3. Item-level approval/disapproval (`POST /payment/iyzipos/item/approve` and `/disapprove`).

If onboarding returns error 2000 / "Bu servis sadece pazaryeri müşterilerine açıktır", ask iyzico integration support to enable Marketplace for Sandbox merchant ID `3435687`.

## Approval safety

The infrastructure gateway exposes item-level approve/disapprove operations using iyzico's `paymentTransactionId`. It does not automatically approve orders. The application must call approval only after delivery is confirmed, persist an idempotent operation state, and reconcile any unknown provider response before retrying.

## Verification checklist

- [ ] Confirm iyzico has enabled Marketplace for Sandbox merchant ID 3435687.
- [ ] Verify API key and secret key are the Sandbox **API Anahtarları** pair.
- [ ] Verify BaseUrl is exactly `https://sandbox-api.iyzipay.com`.
- [ ] Create a test submerchant using authentic test merchant data accepted by iyzico.
- [ ] Confirm the returned `subMerchantKey` is persisted.
- [ ] Create a Checkout Form payment with correct per-item split amounts.
- [ ] Retrieve and verify the payment; persist every `paymentTransactionId`.
- [ ] Test approval and disapproval for a known Sandbox transaction.
- [ ] Test refunds and settlement reconciliation.
- [ ] Keep Production credentials and endpoints out of Sandbox settings.


## Durable Marketplace item approval workflow

The application now stores one `MarketplaceItemApprovals` row per iyzico `paymentTransactionId`.

1. The order must first be saved with status `Delivered`.
2. The delivery domain event queues records only when the associated payment is `Succeeded` and has persisted item-level provider transaction references.
3. A background worker atomically claims `Pending` rows and persists `Processing` before calling iyzico.
4. A confirmed provider response becomes `Succeeded`; a definitive rejection becomes `Failed`; a timeout/ambiguous response becomes `Unknown`.
5. A unique database index on `PaymentTransactionId` prevents duplicate queue records.

**Important recovery rule:** `Processing` and `Unknown` records are never automatically retried. A process may stop after iyzico accepts an approval but before the database records the response. Replaying that request blindly could duplicate or conflict with the financial operation. Reconcile these records against iyzico before any manual state correction or retry.

Apply the new EF Core migration `20261220180000_AddMarketplaceItemApprovals` before enabling the worker in an environment. The worker is registered with the API host and polls pending approvals every 20 seconds.

This workflow is application-side orchestration; it does not prove that Marketplace is activated on the Sandbox account. Do not run a real provider approval test until iyzico confirms activation and a valid Sandbox payment transaction exists.


## Admin approval reconciliation

The admin API exposes the durable queue at `GET /api/admin/marketplace-approvals?status=Unknown&take=100`. Supported status filters are `Pending`, `Processing`, `Succeeded`, `Failed`, and `Unknown`; the response also includes counts by status.

Only an `Unknown` record can be manually reconciled. The endpoint `POST /api/admin/marketplace-approvals/{id}/reconcile` requires all of the following:

- `providerEvidenceConfirmed: true` as an explicit acknowledgement;
- `providerConfirmedApproved` set to the outcome actually verified in the iyzico panel;
- a provider evidence/support reference;
- an explanatory note.

The operation does not call iyzico and does not retry a payment. It records the terminal outcome, administrator ID, UTC reconciliation time, provider reference, and note. A provider-confirmed approval becomes `Succeeded`; a provider-confirmed non-approval becomes terminal `Failed` and is not automatically retried. `Processing` records cannot be changed through this endpoint because a worker may still be awaiting the provider response. Investigate them with iyzico before any operational intervention.

The React admin screen is available at `/admin/marketplace-approvals`.
