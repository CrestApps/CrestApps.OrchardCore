# Accounting Sync

Sends issued invoices and credit notes to an accounting package and records the payments made there on the invoices.
The site stays the system of record for billing; the package keeps the books.

- **One package per site**, chosen in **Settings > Integrations > Accounting** (`ManageIntegrations`). Each package is
  its own feature (QuickBooks Online, Xero) that adds an `IAccountingProvider`. Its credentials are a Data Connection
  (Tools > Data Connectors > Connections) and secrets; every call goes through the egress guard.
- **What goes out:** an invoice when it is issued, a credit note when it is issued (linked to its invoice), customers
  and items the documents need, and, with **Prepaid Revenue** set, the release of prepaid revenue per period (a journal
  from the deferred revenue account to revenue). Nothing issued before **Send documents issued from** (the day the package was chosen) is sent.
  An invoice the site voids or replaces is voided at the package once (an `InvoiceVoid` entry, after the invoice's own
  export; nothing is voided for an invoice that was never sent). Xero refuses a taxed line whose tax category has no
  Xero tax rate mapped, and an export whose total at Xero differs from the site's fails for a person to check.
- **What comes in:** payments. The package's webhook (`POST /accounting-sync/webhooks/{provider}`, signature checked)
  says a payment or an invoice changed; the sync reads the payment and records it on the invoice it was applied to,
  once, with the reference `accounting:{provider}:{payment id}`. Only money is recorded: the share of a QuickBooks
  Online payment that applies a credit memo is not. A payment on an invoice the sync did not send is left alone.
  One the invoice can't take, or that the package voids later, becomes a payment issue once (with Checkout on).
  Nothing else the package changes comes back: an issued document is never edited in either direction, only voided.
- **Exactly once.** Every document, payment check and release is one entry of the sync log, a leased work queue keyed
  by what it is (`{provider}:{kind}:{local id}`), so asking twice or at the same time queues it once; the package gets
  the entry id as its idempotency key; a payment is recorded under a lock after checking the ledger for its reference.
- **Retries.** A package that is down or refuses a call is tried again after 1 minute, doubling up to 6 hours, ten
  times; then the entry fails and **Retry** in the sync log queues it again. Something only a person can fix (a line
  with no item, no deferred revenue item) waits without using an attempt and says what to do.
- **Mappings** (Commerce > Accounting Sync > Mappings, `ManageAccountingSync`) pair a customer, product, line kind
  (`kind:Labor`) or tax category with its record at the package. Customers and products are mapped by the sync the
  first time it sends them; add or change one by hand when the package already has the record. The editor picks the
  customer by name, and the package's record from the package when its provider implements `IAccountingRecordSearch`
  (QuickBooks Online and Xero do) and is connected; the settings' default and deferred revenue items are picked the same way.
- **Sync Log** (Commerce > Accounting Sync > Sync Log, `ViewAccountingSyncLog`) lists every entry with its state,
  attempts and last error; amounts only with `ViewAccountingFinancials`. **Sync Now** (unavailable until a package is chosen)
  queues issued invoices that were missed and runs what is due. A background task does the same every five minutes,
  and another queues prepaid revenue releases each night.
- Permissions: **Manage the connections to outside systems** (`ManageIntegrations`), **Manage the accounting mappings
  and retry the accounting sync** (`ManageAccountingSync`, implied by it), **View the accounting sync log**
  (`ViewAccountingSyncLog`, implied by that) and **View the amounts of the accounting sync** (`ViewAccountingFinancials`,
  implied by nothing).
- The **AccountingMappings** recipe and deployment steps import and export the mappings; the settings travel with the
  site settings. The sync log is operational and is not exported.
- With Workflows on: the **Accounting Document Exported**, **Accounting Payment Imported**, **Accounting Sync Failed**
  and **Accounting Mapping Changed** events, and the **Export to Accounting** and **Retry Accounting Sync** tasks.
- With Data Pipelines on: the **Accounting Sync** data source, with the **Sync log** data set and, for people who may
  see amounts, **Sync log with amounts**.
- Modules add prepaid revenue with `AddPrepaidRevenueSource<T>()` (Agreement Billing does, for prepaid blocks and retainers)
  and react to the sync with `AddAccountingSyncObserver<T>()`.

See the [documentation](https://orchardcore.crestapps.com/docs/modules/accounting-sync).
