# iyzico Settlement Reconciliation

## Purpose

This module imports an iyzico settlement CSV, matches transaction rows to Pazora payment/refund records, and keeps a separate bank-statement confirmation state. It does not recognize revenue and never changes payment or refund state.

## Import

Super Admin/Admin endpoint:

- `POST /api/admin/revenue/settlements/iyzico/import`
- Multipart form field: `file`
- CSV only, maximum 10 MB and 20,000 transaction rows.
- SHA-256 file hash is unique; uploading the same file again returns the existing batch instead of duplicating rows.

The parser accepts the transaction section and the separate summary header/data section used by iyzico settlement files. It accepts the documented field aliases, including:

- `transactionDate`, `transactionType`, `transactionStatus`
- `paymentTxId`, `paymentId`, `conversationId`, `refundConversationId`
- `price`, `paidPrice`, `transactionCurrency`
- `iyziCommissionFee`, `settlementAmount`, `subMerchantPayoutAmount`
- `settlementReferenceCode`, `settlementResolveDate`
- Summary values `netAmount`, `totalMerchantPayoutAmount`, `bankReferenceCode`, `bankName`, `settlementCurrency`

The importer intentionally does not persist buyer names, phone numbers, email addresses, BINs, card details, or full IBAN values from the report.

## Matching rules

- `POSTAUTH` / `PAYMENT`: match by the internal `conversationId`, then validate provider payment ID, currency, and either the stored iyzico item transaction or the single-payment amount.
- `REFUND`: match by `refundConversationId` to the persisted idempotency key and validate amount, currency, and item transaction ID where available.
- Legacy B2C payments without a persisted `paymentTransactionId` are left unmatched for manual reconciliation; the importer does not guess.
- `AUTH`, `PREAUTH`, `CANCEL`, `CHARGE`, `DISPUTE`, and unknown transaction types are marked for review and are not treated as settled payments.
- A discrepancy or unmatched row never changes the financial ledger.

## Review endpoints

- `GET /api/admin/revenue/settlements?take=50`
- `GET /api/admin/revenue/settlements/{batchId}`

Provider reconciliation status is `Matched`, `PartiallyMatched`, or `Discrepancy`.

## Bank statement confirmation

The iyzico settlement report is provider evidence, not proof that the funds arrived in Pazora's bank account. After checking the actual bank statement, an administrator can submit:

- `POST /api/admin/revenue/settlements/{batchId}/bank-match`
- JSON fields: `bankReferenceCode`, `amount`, `currency`, `statementDateUtc`

The system requires an exact bank reference, currency, and payout amount match. It stores the statement reference/amount/date and marks the batch `Matched` or `Discrepancy`.

This is a manual bank-statement confirmation. Automatic SFTP retrieval and bank API integration are not enabled until iyzico SFTP credentials/IP allowlisting and the bank's statement integration/format are supplied.

## Official provider documentation

- https://docs.iyzico.com/en/advanced/settlement-files
- https://docs.iyzico.com/en/advanced/sftp
