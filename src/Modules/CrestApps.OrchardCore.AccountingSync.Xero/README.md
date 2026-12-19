# Accounting Sync: Xero

Connects the [Accounting Sync](../CrestApps.OrchardCore.AccountingSync/README.md) to Xero through its Accounting API
(`api.xro/2.0`).

- Feature: `CrestApps.OrchardCore.AccountingSync.Xero` (needs Accounting Sync and the HTTP Data Connector).
- **Connection.** Create an HTTP API data connection with OAuth 2 authentication: the app's client ID and client secret
  (the token URL defaults to `https://identity.xero.com/connect/token`). In **Settings > Integrations > Accounting**
  choose Xero, the connection, the tenant ID of the organisation, the secret that holds the refresh token and the secret
  that holds the webhook key, and the revenue and deferred revenue account codes. The sync refreshes the access token
  under a lock and saves each rotated refresh token back to its secret.
- **What is sent.** Contacts (found by name, else created), items (found by code, else created; the code is the item
  id, at most 30 characters), invoices (`ACCREC`, authorised), credit notes (`ACCRECCREDIT`, allocated to their
  invoice) and, for prepaid revenue, posted manual journals. Each call carries the sync entry's id as
  `Idempotency-Key`.
- **Payments.** The webhook (`/accounting-sync/webhooks/Xero`, header `x-xero-signature`, HMAC-SHA256 in Base64)
  reports changed invoices of the configured organisation; the sync reads the invoice's payments.
- Every call goes through the egress guard (`CrestApps.AccountingSync.Xero`); throttling (429) and server errors are
  retried by the sync log, a validation error (400) is not.
