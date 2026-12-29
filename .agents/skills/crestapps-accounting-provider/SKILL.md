---
name: crestapps-accounting-provider
description: >
  Skill for connecting CrestApps.OrchardCore Accounting Sync (CrestApps.OrchardCore.AccountingSync, Abstractions and
  Core) to another accounting package: a provider feature that implements IAccountingProvider and registers it with
  services.AddAccountingProvider<T>(), calls the package through AccountingApiClient (AddAccountingApiClient, OAuth
  refresh tokens kept in a secret, egress-guarded HTTP client), finds or creates customers and items, creates invoices,
  credit notes and journals once per idempotency key, voids invoices, reads payments and signed webhooks, returns
  AccountingCallResult with CanRetry, and optionally implements IAccountingRecordSearch for the pickers. QuickBooks
  Online and Xero are the reference providers. Use this skill whenever the request is to "sync invoices to <package>",
  "add an accounting provider", "connect <package> to Accounting Sync" or extend Accounting Sync.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# Adding an accounting package to Accounting Sync

Accounting Sync sends issued invoices and credit notes to one accounting package, and brings the payments recorded
there back to the invoices. The site is the system of record for billing; the package keeps the books. The sync owns
the queue, the mappings, the retries and the log. A **provider** only talks to the package: one call per record, each
create sent with an idempotency key. `CrestApps.OrchardCore.AccountingSync.Xero` and
`CrestApps.OrchardCore.AccountingSync.QuickBooksOnline` are the reference providers.

## 1. The provider feature

Each package is its own module and feature, depending on Accounting Sync and on the HTTP API Data Connection that
holds its OAuth client:

```csharp
[assembly: Feature(
    Id = "CrestApps.OrchardCore.AccountingSync.Contoso",
    Name = "Accounting Sync - Contoso",
    Category = "Commerce",
    Dependencies =
    [
        AccountingSyncConstants.Features.AccountingSync,

        // The OAuth client is kept in an HTTP API Data Connection.
        DataConnectorConstants.Features.Http,
    ]
)]

public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAccountingApiClient(ContosoAccountingProvider.HttpClientName);
        services.AddAccountingProvider<ContosoAccountingProvider>();
    }
}
```

Reference `CrestApps.OrchardCore.AccountingSync.Abstractions` and `.Core` (for `AccountingApiClient`), never the
Accounting Sync module. **Settings > Integrations > Accounting** lists every registered provider and the site picks one.

## 2. Calling the package

`AccountingApiClient` (registered by `AddAccountingApiClient(httpClientName)`) does what every package needs:

- `GetConnectionAsync(defaultBaseUrl, defaultTokenUrl)` reads the settings' Data Connection (client id, client secret,
  optional base and token URLs), the company id and the refresh token secret, or returns what is missing. Return that
  error from `GetNotReadyReasonAsync`.
- `SendAsync(httpClientName, connection, createRequest)` adds the access token, refreshes it under a lock when the
  package refuses it (`OAuthRefreshTokenService` of Data Connectors, which also keeps the rotated refresh token), and
  sends through the egress-guarded client, so
  the site's own network is refused. `createRequest` is called again for the second try.

Add no resilience handler: the sync's queue retries with back-off, and every write carries an idempotency key.

## 3. The contract

| Member | What it does |
| --- | --- |
| `Name`, `DisplayName` | The technical name kept on mappings and log keys (`Xero`), and the package's name |
| `WebhookSignatureHeader`, `WebhookSignatureScheme` | The header carrying the webhook signature and the `IWebhookSignatureValidator` scheme that checks it (`AccountingSyncConstants.HmacSha256Base64Scheme`); `null` header when the package sends no webhooks |
| `GetNotReadyReasonAsync` | Why calls can't be made yet, or `null` |
| `FindOrCreateCustomerAsync(AccountingCustomer)` | Find the customer by name, else create it; return its id |
| `FindOrCreateItemAsync(AccountingItem)` | The same for an item (product or line kind) |
| `CreateDocumentAsync(AccountingDocument)` | Create an invoice or credit note (`Kind` is one of `AccountingSyncConstants.EntryKinds`) once for `IdempotencyKey`; return its id and number. Every id in it is already the package's |
| `VoidInvoiceAsync(externalId, idempotencyKey)` | Void an invoice the sync created; voiding one already void succeeds. Keep the default (a refusal) when the package can't, so a person voids it by hand |
| `CreateJournalAsync(AccountingJournal)` | Create a journal (prepaid revenue released from deferred revenue) once for its key |
| `GetPaymentsAsync(AccountingWebhookChange)` | Read the payments a change names (a payment, or an invoice whose payments changed), each with the invoices it was applied to; a voided payment is marked `Voided`, and a deleted one gives no payment (a success with an empty list, not a failure). The sync then reports the payment it had recorded as a payment issue. An invoice change returns every payment still on the invoice |
| `ReadWebhook(body)` | Turn a webhook body (its signature already checked) into `AccountingWebhookChange(kind, externalId, changeId)` with `OccurredUtc` when the package says; `Kind` is one of `AccountingSyncConstants.ChangeKinds`; leave out what the sync doesn't act on, but keep a payment that was voided or deleted |

Return `AccountingCallResult.Success(externalId, externalName)` or `AccountingCallResult.Failure(error, canRetry)`.
`canRetry: true` is for a package that is down, busy or rate-limited; `false` for a refusal a person must fix. The same
goes for `AccountingPaymentsResult`.

## 4. Exactly once

- Send `document.IdempotencyKey` (the sync log entry's id) in the package's idempotency mechanism (Xero's
  `Idempotency-Key` header, QuickBooks' `requestid`), so a create sent again after a lost answer gives back the first
  record.
- Never edit a document at the package. A correction is a credit note; an invoice the site voids or replaces is voided.
- Compare the total the package computed with the site's when the package recalculates tax, and fail the entry with a
  clear reason when they differ.

## 5. Pickers

When the package can be searched, also implement `IAccountingRecordSearch.SearchAsync(kind, query, count)` (kinds are
`AccountingSyncConstants.MappingKinds`: `Customer`, `Item`, `TaxCode`) returning `AccountingRecordOption(id, name)`. The
settings and mapping editor then pick records from the package instead of typing ids.

## 6. Tests

Test against recorded payloads of the package's documented API and webhooks, with a fake `HttpMessageHandler`; no test
calls the package. Cover the idempotency key on every create, a retried create, a refusal (`canRetry: false`), an
expired token, and each webhook kind.

## Pitfalls

- Never log or return a token, secret or full request body.
- Never call the package with your own `HttpClient`; use `AccountingApiClient` so egress rules and token refresh apply.
- Money arrives already rounded in the document's currency; send the amounts as they are.
- Say in the docs that the provider was built from the published API documentation if it hasn't run against a live
  account.
