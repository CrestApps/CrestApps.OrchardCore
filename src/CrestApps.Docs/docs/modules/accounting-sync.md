---
sidebar_label: Accounting Sync
title: Accounting Sync
description: "The Accounting Sync module: issued invoices and credit notes sent once to an accounting package, payments recorded there brought back once, mappings, the sync log on a leased work queue, deferred revenue releases, and the QuickBooks Online and Xero providers."
user_manual: user-manual/finance/accounting-sync
---

The **Accounting sync** feature (`CrestApps.OrchardCore.AccountingSync`) sends issued invoices and credit notes to one accounting package and records the payments made there on the invoices. The site is the system of record for billing; the package keeps the books. It depends on Invoicing, the Webhooks provider inbox, Rate Limits and Orchard Core Secrets, which keeps the package's credentials.

| Project | What it holds |
| --- | --- |
| `CrestApps.OrchardCore.AccountingSync.Abstractions` | `IAccountingProvider`, `IAccountingSyncService`, `IAccountingMappingManager`, `IPrepaidRevenueSource`, `IAccountingSyncObserver`, the records (`AccountingMapping`, `AccountingSyncEntry`, `AccountingSyncSettings`), permissions and constants |
| `CrestApps.OrchardCore.AccountingSync.Core` | The sync service, the queue's work handler, the document exporter, the payment importer, the webhook inbox handler, the stores and indexes, and `AccountingApiClient` (egress-guarded calls with an OAuth access token, for providers) |
| `CrestApps.OrchardCore.AccountingSync` | Settings, admin lists, recipe and deployment steps, workflows, data sets and background tasks |
| `CrestApps.OrchardCore.AccountingSync.QuickBooksOnline` | The QuickBooks Online provider feature |
| `CrestApps.OrchardCore.AccountingSync.Xero` | The Xero provider feature |

## The provider contract

`IAccountingProvider` (registered with `AddAccountingProvider<T>()`) finds or creates customers and items, creates documents (invoices and credit notes) and journals, voids an invoice it created (`VoidInvoiceAsync`; a provider that can't keeps the default, which fails the entry so a person voids it at the package), reads the payments a webhook change names, and reads a webhook body into changes (`AccountingWebhookChange`). Each create carries an idempotency key (the sync entry's id), so a retried call creates nothing twice at the package. `AccountingCallResult` says whether a failure can be retried.

A provider that can be searched also implements `IAccountingRecordSearch` (`SearchAsync(kind, query, count)` by mapping kind, returning `AccountingRecordOption` id and name); QuickBooks Online and Xero do. While the chosen package implements it and is ready (`GetNotReadyReasonAsync` returns nothing), the settings' **Default item** and **Deferred revenue item** and the mapping editor's package record are picked with the item selector from `GET Admin/api/crestapps/accounting-sync/package-records/search?kind=&query=`; otherwise the ids are typed (the settings show them read-only with a hint until the package is connected). The mapping editor picks a customer from `GET Admin/api/crestapps/accounting-sync/customers/search` (every kind of the `IPartyDirectory`). Both need `ManageAccountingSync`.

## Exactly once

Every document, payment check and prepaid release is an `AccountingSyncEntry` of the sync log, a leased work queue (`ILeasedWorkQueue<AccountingSyncEntry>`, collection `AccountingSyncLog`) keyed `{provider}:{kind}:{local id}`. Queueing takes a lock on the key and checks the key in its own scope, so asking twice, or from several requests at once, queues one entry. A payment is recorded under a lock on the payment and invoice, after checking the ledger for the reference `accounting:{provider}:{payment id}`; a payment on an invoice the sync did not send is left alone. An issued document is never edited in the package, only voided when the site voids or replaces the invoice, and nothing but payments comes back.

`AccountingInvoiceObserver` queues an invoice or credit note when it is issued (on or after **Send documents issued from**), and an `InvoiceVoid` entry when an invoice is voided or replaced by another invoice. The void waits while the invoice's own entry is pending, does nothing for an invoice that was never sent, and otherwise voids the package's copy once (with the void entry's id as its idempotency key), so the package no longer counts it in receivables and revenue. The background task runs due entries every five minutes and queues issued invoices that were missed.

`IAccountingSyncService.QueueMissedDocumentsAsync` queues what has no entry yet: every invoice, credit note and void in range, oldest first, at most 500 at once (`AccountingSyncConstants.MaxMissedDocumentsPerRun`). The background task calls it every five minutes and goes on with the rest on its next runs, so moving **Send documents issued from** back sends all the earlier documents. Once everything in range was checked, the runs look only at the documents issued in the last seven days, and at all of them again once a day, after a restart or when the settings change.

## Payments that need a person

The ledger is never corrected behind anyone's back. When [Checkout](checkout.md) is on, these become a payment issue (`IPaymentIssueRecorder`, **Commerce** → **Payment issues**), which points at the invoice's transaction and names the package's payment; without Checkout only the sync log tells:

- `PaymentNotApplied`: a payment the package has on an invoice the site sent, but that can't be recorded on it (the invoice is void or gone, paid already, or in another currency), or the part of a payment that was more than the invoice still owed.
- `PaymentReturned`: a payment recorded here before that the package has voided or deleted since, or taken off the invoice. The sync notices it when the package tells of the payment or of the invoice. The payment stays on the ledger until a person reverses it, and one that was reversed already is not reported.

Each is reported once per payment and invoice, however often the payment is checked: the entry of the invoice's export keeps what was reported (`AccountingSyncEntry.ReportedPaymentIssues`). An issue that could not be saved is tried again by the next check.

## Retries

The queue runs on `LeasedWorkRunner<AccountingSyncEntry>` with `AccountingSyncWorkHandler`. A failure that can be retried is tried again after 1 minute, doubling up to 6 hours, ten times (`LeasedWorkBackoff.Exponential`); then the entry is dead-lettered, and **Retry** (or `IAccountingSyncService.RetryAsync`) queues it again. Something only a person can fix (a line with no item, no deferred revenue item or account) waits without using an attempt. The provider HTTP clients have no resilience handler of their own: the queue is the retry.

## Mappings

`AccountingMapping` pairs a local record with its id at the package, by kind: `Customer` (a party, `Account:{id}`), `Item` (a product id or a line kind, `kind:Labor`), `TaxCode` (a tax category). Customers and items are mapped by the sync the first time it sends them. **Commerce > Accounting sync > Mappings** (`/Admin/accounting-sync/mappings`) lists and edits them; the **AccountingMappings** recipe and deployment steps import and export them.

## Deferred revenue

The platform recognizes no revenue. A module that sells prepaid work registers an `IPrepaidRevenueSource` (`AddPrepaidRevenueSource<T>()`):

- `IsPrepaidAsync(invoice, line)` says whether an invoice line is prepaid; such a line posts to the **Deferred revenue item**.
- `ListUsageAsync(from, to)` lists the usage of prepaid entitlements in periods that ended between two days, valued at what was prepaid. Each nightly run queues one release per period (key `{provider}:release:{usage key}`): a journal from the **Deferred revenue account** to the **Revenue account**, dated the period's end.

[Agreement Billing](agreements-invoicing.md) registers `AgreementPrepaidRevenueSource` when Accounting Sync is on: the recurring lines of block-hours and retainer agreements and their top-ups are prepaid; each unit a period used or let expire is valued at what paid for it: a unit of the allowance (or carried from an earlier period) at what Agreement Billing billed of the recurring lines for the days of the period, over the period's allowance, when the agreement has one prepaid entitlement (a yearly fee is spread over its days, and a fee that was let go or never billed releases nothing), and a unit of a top-up at the top-up's price over its amount (money at itself). The prepaid lines are found by their invoice lines' source `Agreement`, `{agreementId}|{key of the charge}`. Overage is billed on its own and not released.

## Providers

Both providers read their connection from an HTTP API Data Connection (OAuth 2: client ID, client secret, optional token URL and base URL) and the refresh token from a text secret. `OAuthRefreshTokenService` ([Data Connectors](data-connectors.md)) turns it into access tokens and keeps each rotated refresh token, one request at a time. Every call goes through `EgressNetwork.AddEgressGuardedHttpClient`. Webhooks arrive on `POST /accounting-sync/webhooks/{provider}`, are checked with HMAC-SHA256 in Base64 against the webhook key (`IWebhookSignatureValidator`), kept protected in the settings (`AccountingSyncSettings.WebhookKey`) or in a secret (`WebhookKeySecretName`), stored in the provider webhook inbox and handled by `AccountingWebhookInboxHandler`, which queues one payment check per change.

| | QuickBooks Online | Xero |
| --- | --- | --- |
| Feature | `CrestApps.OrchardCore.AccountingSync.QuickBooksOnline` | `CrestApps.OrchardCore.AccountingSync.Xero` |
| API | `v3/company/{realm id}`, minor version 75 | `api.xro/2.0`, `xero-tenant-id` header |
| Idempotency | `requestid` query value | `Idempotency-Key` header |
| Documents | Invoice, CreditMemo, JournalEntry | Invoice (`ACCREC`), CreditNote (`ACCRECCREDIT`, allocated to its invoice), ManualJournal |
| Void | `invoice?operation=void` with the invoice's current `SyncToken` | Invoice status `VOIDED`; Xero refuses an invoice with payments allocated, and the entry fails with its reason |
| Tax | The document's tax total is sent as `TxnTaxDetail.TotalTax` | A taxed line needs its tax category mapped to a Xero tax rate, or the document is refused before it is sent; a document whose total at Xero differs from the site's fails the entry, for a person to correct at Xero |
| Payments | A payment's lines that link credit memos are taken off its invoice lines: a credit memo applied through a payment of zero records nothing, and only the money received is recorded | One payment per invoice |
| Webhook header | `intuit-signature` | `x-xero-signature` |

The providers were built against the packages' published API documentation and tested with recorded payloads; they have not been exercised against live accounts.

## Permissions

| Permission | Grants |
| --- | --- |
| `ManageIntegrations` | **Settings > Integrations > Accounting** (registered with `AddSiteSettingsPermission`) |
| `ManageAccountingSync` | Mappings and retries; implied by `ManageIntegrations` |
| `ViewAccountingSyncLog` | The sync log; implied by `ManageAccountingSync` |
| `ViewAccountingFinancials` | The amounts of the sync log and its data set |

## Workflows, data sets and extension points

- Events: **Accounting Document Exported**, **Accounting Payment Imported**, **Accounting Sync Failed**, **Accounting Mapping Changed**. Tasks: **Export to Accounting**, **Retry Accounting Sync**.
- Data Pipelines: the **Accounting sync** data source with the **Sync log** data set and, with `ViewAccountingFinancials`, **Sync log with amounts**.
- `IAccountingSyncObserver` (`AddAccountingSyncObserver<T>()`) hears each entry that completes or fails and each payment recorded.
