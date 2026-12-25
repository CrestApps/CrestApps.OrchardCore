# Accounting Sync: QuickBooks Online

Connects the [Accounting Sync](../CrestApps.OrchardCore.AccountingSync/README.md) to QuickBooks Online through its
Accounting API (`v3/company/{realm id}`, minor version 75).

- Feature: `CrestApps.OrchardCore.AccountingSync.QuickBooksOnline` (needs Accounting Sync and the HTTP Data Connector).
- **Connection.** Create an HTTP API data connection with OAuth 2 authentication: the app's client ID and client secret,
  and the token URL only to override `https://oauth.platform.intuit.com/oauth2/v1/tokens/bearer`; the base URL only to
  use the sandbox (`https://sandbox-quickbooks.api.intuit.com`). In **Settings > Integrations > Accounting** choose
  QuickBooks Online, the connection, the company (realm) ID, the secret that holds the refresh token and the secret
  that holds the webhook verifier token. The sync refreshes the access token under a lock and saves each rotated refresh
  token back to its secret. Getting the first refresh token (the consent flow) is done outside the site for now.
- **What is sent.** Customers (found by display name, else created), items (found by name, else created as services
  with the revenue account as their income account), invoices, credit memos and, for prepaid revenue, journal entries.
  Each create carries the sync entry's id as `requestid`, so a retried call creates nothing twice.
- **Payments.** The webhook (`/accounting-sync/webhooks/QuickBooksOnline`, header `intuit-signature`, HMAC-SHA256 in
  Base64) reports changed payments and invoices of the configured company; the sync reads the payment and its linked
  invoices.
- A credit memo is not applied to its invoice in QuickBooks Online; its private note names the invoice.
- Every call goes through the egress guard (`CrestApps.AccountingSync.QuickBooksOnline`); throttling (429), conflicts
  and server errors are retried by the sync log, a refused call (400) is not.
