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
