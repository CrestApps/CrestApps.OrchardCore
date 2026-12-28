# 10. General ledger, period close and bank reconciliation

Status: plan, not started (2026-12-28). Nothing described under "Work" is built. Checked against `main` at 159a3d2b, and against PRs #1319, #1558 and #1706 at the commits 5e474404, 22254a30 and 92ba0cf9.

This plan adds the accounting books: a double-entry general ledger that the site's own invoices, payments, orders, payroll, banking, tax and stock post to, with statements, bank reconciliation and a controlled period close. It is for a business that wants to close its month inside CrestApps instead of in outside accounting software. The maintainer agreed that the books left out of scope by the invoicing plan (a double-entry general ledger with period close, statements and bank reconciliation) should be implemented.

A site that keeps outside accounting software is not affected: every feature here is off by default, and with the features off nothing is recorded, posted, scheduled or shown.

## Contents

1. [Outcome and limits](#1-outcome-and-limits)
2. [What exists today](#2-what-exists-today)
3. [Gaps](#3-gaps)
4. [Definition of complete](#4-definition-of-complete)
5. [Design and where the code goes](#5-design-and-where-the-code-goes)
6. [Work](#6-work)
7. [Tests](#7-tests)
8. [Risks and the hardest part](#8-risks-and-the-hardest-part)
9. [What needs a person](#9-what-needs-a-person)
10. [Dependencies and shared work](#10-dependencies-and-shared-work)
11. [Open questions](#11-open-questions)
12. [Assumptions and what was not verified](#12-assumptions-and-what-was-not-verified)

## 1. Outcome and limits

### What it is

- **Books:** a chart of accounts, dimensions, fiscal periods, and immutable balanced journal entries that are corrected only by reversal.
- **Automatic posting:** each money event of the site becomes one journal entry, however many records (order, invoice, transaction, payout) describe it, through posting rules kept as versioned data. From an entry a person opens the source record; from the record they open the entry.
- **Statements:** trial balance, general ledger detail, profit and loss, balance sheet and indirect cash flow, with comparative columns, by dimension, exported in the formats Reports already has.
- **Proof that the parts agree:** a report per control account (receivables, payables, inventory, payroll liabilities, sales tax, gift cards, customer credit, processor clearing, undeposited funds) that compares the owner's own balance with the ledger and lists each difference.
- **Bank reconciliation:** bank lines from Plaid or a file, matched to entries, and a statement reconciled to zero.
- **Close:** a checklist with approvals, period states, accruals and deferrals, currency revaluation and year end.
- **Supplier bills:** a small payables block, because a profit and loss without supplier costs is not a usable month (decision D9).

### What it is not

- Not tax, audit or accounting advice, and not a claim of compliance with US GAAP or IFRS. It is a tool that can produce books an accountant accepts. Every default posting in section 5.7 needs an accountant's sign-off before it leaves draft.
- Not a replacement for the subledgers. [Transactions stays the complete customer ledger](../invoicing/invoicing-plan.md) (decision ID5 there): what is owed, paid, credited and refunded is recorded, corrected, aged and shown to customers there. The general ledger summarizes it in accounts and never writes to it.
- **Out of scope:** consolidation and intercompany elimination, budgets, multi-element revenue allocation (standalone selling price, variable consideration), lease accounting, hedge accounting, perpetual standard costing, landed cost, encumbrance accounting, statutory audit files per country (they fit the export seam later), supplier e-invoice receipt and scanning, 1099 filing for suppliers (Payroll owns the form), and corporate card program management.
- **Later, not in this plan:** a fixed asset register with depreciation methods. [Assets](../../../src/Abstractions/CrestApps.OrchardCore.Assets.Abstractions) owns equipment and would gain a depreciation feature that emits financial events. Until then a recurring journal (10-P7-1) posts straight-line depreciation.

## 2. What exists today

Verified by opening the files named, searching the C# sources of `src/` and `tests/`, and reading the plans under [`docs/engineering`](..). No code was built or run.

| Area | What it does today | Evidence |
| --- | --- | --- |
| General ledger | None. No chart of accounts, balanced journal, fiscal period or posting rule type exists on `main` or in the pull requests named above. The invoicing plan lists it as out of scope | Search of `src/`; [invoicing plan, section 25](../invoicing/invoicing-plan.md) |
| Transactions, called "the ledger" in the catalog and plans | The customer ledger. One record per amount a payer owes, with a timeline (payment, adjustment, refund, reversal) that is corrected by adding a reversing event. Every new event has an id; events stored before ids existed have none. Single-sided: no accounts, no debit and credit | [`Transaction.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Transactions.Abstractions/Models/Transaction.cs), [`TransactionEvent.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Transactions.Abstractions/Models/TransactionEvent.cs), decision ID5 in the invoicing plan |
| Other things named "ledger" | `BalanceLedger` (gift cards, store credit), `IQuantityLedger<T>` (time off, credits), `MarketplaceLedger` (commission arithmetic). None is double-entry | [`BalanceLedger.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Payments.Abstractions/BalanceLedger.cs), [`IQuantityLedger.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Abstractions/Ledgers/IQuantityLedger.cs), [`MarketplaceLedger.cs`](../../../src/Modules/CrestApps.OrchardCore.Marketplace/Services/MarketplaceLedger.cs) |
| Money | `Money.Round`, `Money.ToMinorUnits`, `Money.Allocate` (exact split) and one precision table | [`Money.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Payments.Abstractions/Money.cs), [`CurrencyScale.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Abstractions/Currencies/CurrencyScale.cs) |
| Invoices and credit notes | Immutable once issued; lines with net, tax and service dates; taxes per rate; deposits (`InvoiceKind.Prepayment` and `DocumentLineKind.Deposit`); debit notes; document exchange rate; an `IInvoiceObserver` | [`InvoicingDocument.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Invoicing.Abstractions/Models/InvoicingDocument.cs), [`IInvoiceObserver.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Invoicing.Abstractions/Services/IInvoiceObserver.cs) |
| How observers run | Invoice observers and the payment handlers of Transactions run after the change is saved; one that fails is logged and not called again. Some order handlers (`PaidAsync`, `CanceledAsync`) run inside the order's own unit of work, where an exception rolls the change back | [`InvoiceObserverNotifier.cs`](../../../src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/InvoiceObserverNotifier.cs), [`TransactionPaymentHandlerExtensions.cs`](../../../src/Core/CrestApps.OrchardCore.Transactions.Core/Services/TransactionPaymentHandlerExtensions.cs), [`IOrderEventHandler.cs`](../../../src/Core/CrestApps.OrchardCore.Orders.Core/Services/IOrderEventHandler.cs) |
| Outbound webhook events | `invoice.issued`, `order.paid`, `order.refunded` and others, published from the same observers to outside systems that subscribe, through a retried outbox whose finished deliveries are kept 30 days by default | [`IWebhookPublisher.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Webhooks.Abstractions/IWebhookPublisher.cs), [`InvoiceWebhookObserver.cs`](../../../src/Modules/CrestApps.OrchardCore.Invoicing/Services/InvoiceWebhookObserver.cs), [`CommerceWebhookEvents.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Abstractions/Webhooks/CommerceWebhookEvents.cs), [webhooks](../../../src/CrestApps.Docs/docs/modules/webhooks.md) |
| Orders | Lines, taxes, discounts, balance tenders, refunds, disputes. The status `Paid` means the checkout completed: an order placed on account or to be paid offline is `Paid` while a transaction is still outstanding | [`Order.cs`](../../../src/Core/CrestApps.OrchardCore.Orders.Core/Models/Order.cs), slice B7 in the invoicing plan |
| One sale, several records | With Invoicing on, an order's invoice either takes over the order's transaction or posts one of its own, and the order's payment and gift card tenders are then recorded on that transaction too. Shipping added at checkout becomes a debit note; a checkout discount or an order refund becomes a credit note. A payment schedule cancels the invoice's transaction and replaces it with one per installment | [`OrderDocuments.cs`](../../../src/Modules/CrestApps.OrchardCore.Invoicing/Orders/OrderDocuments.cs), [`OrderInvoicing.cs`](../../../src/Modules/CrestApps.OrchardCore.Invoicing/Orders/OrderInvoicing.cs), [`InvoiceScheduleStarter.cs`](../../../src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/InvoiceScheduleStarter.cs), [`DefaultInstallmentPlanService.cs`](../../../src/Core/CrestApps.OrchardCore.Subscriptions.Core/Services/DefaultInstallmentPlanService.cs) |
| Subscription sign-up | Its checkout is started with the reference `Subscription`: paid online, it leaves a subscription and payment attempts, with no order, invoice or transaction | [`SubscriptionCheckout.cs`](../../../src/Core/CrestApps.OrchardCore.Subscriptions.Core/SubscriptionCheckout.cs), [`SubscriptionsController.cs`](../../../src/Modules/CrestApps.OrchardCore.Subscriptions/Controllers/SubscriptionsController.cs) |
| Payment attempts and refunds | Provider, confirmed amount and tax, live or test mode, returned payments. No processor fee and no payout to the bank is recorded | [`PaymentAttempt.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Transactions.Abstractions/Models/PaymentAttempt.cs), [`PaymentRefund.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Transactions.Abstractions/Models/PaymentRefund.cs); a search of the Stripe and Checkout projects for payout, fee and balance transaction finds nothing |
| Payroll journal | Turns each pay statement line into a debit and a credit with account codes typed as text; read through the **Journal entries** data set and exported by a Data Pipeline. The payroll plan decided "the journal is exported" | [`PayrollJournal.cs`](../../../src/Core/CrestApps.OrchardCore.Payroll.Core/Services/PayrollJournal.cs), [`PayrollJournalSettings.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Payroll.Abstractions/Models/PayrollJournalSettings.cs), [payroll plan](../payroll/payroll-plan.md) |
| Bank accounts, checks, disbursements, debits | The business's accounts, a check register with void, stop and clear on a date, payouts with batches, returns. A disbursement by check also has a check record, and a vendor payout is also a disbursement. No bank statement, bank line or reconciliation exists | [`CheckRecord.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Banking.Abstractions/Checks/Models/CheckRecord.cs), [`Disbursement.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Banking.Abstractions/Disbursements/Models/Disbursement.cs) |
| Plaid | `IPlaidClient.SyncTransactionsAsync` is implemented and unit tested, and **no product code calls it**. The link flow asks for the `auth` product by default | [`IPlaidClient.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Plaid.Abstractions/Services/IPlaidClient.cs), [`PlaidClient.cs`](../../../src/Core/CrestApps.OrchardCore.Plaid.Core/Services/PlaidClient.cs), [`PlaidClientTests.cs`](../../../tests/CrestApps.OrchardCore.Tests/Plaid/PlaidClientTests.cs) |
| Sales tax returns | Returns per period with boxes, payments and `ITaxReturnObserver`. `ITaxReturnDataProvider` ("figures from a module's own books") has **no implementation** | [`ITaxReturnService.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Taxation.Abstractions/Services/ITaxReturnService.cs) |
| Inventory | Immutable stock movements in whole units. Cost exists only on purchase order lines, not on movements or stock | [`StockMovement.cs`](../../../src/Core/CrestApps.OrchardCore.Inventory.Core/Models/StockMovement.cs), [`PurchaseOrder.cs`](../../../src/Core/CrestApps.OrchardCore.Inventory.Core/Models/PurchaseOrder.cs) |
| Exchange rates | Dated rates to a base currency with a provider seam | [`IExchangeRateService.cs`](../../../src/Abstractions/CrestApps.OrchardCore.ExchangeRates.Abstractions/Services/IExchangeRateService.cs) |
| Supplier bills | None. Purchase orders exist; "purchase-side documents" are out of the invoicing plan's scope | [invoicing plan, section 25](../invoicing/invoicing-plan.md) |
| Shared platform pieces | Leased work queue with retry, gap-free number series, `RecordRef`, approvals, attachments, timeline, resumable upgrade steps, reports with CSV, Excel and PDF export, a SQL aggregator that documents that SQLite sums decimals inexactly, a work queue runner that handles each item in a scope of its own | [building blocks](../building-blocks.md), [`ILeasedWorkQueue.cs`](../../../src/Abstractions/CrestApps.OrchardCore.Abstractions/WorkQueues/ILeasedWorkQueue.cs), [`LeasedWorkRunner.cs`](../../../src/Core/CrestApps.OrchardCore.YesSql.Core/WorkQueues/LeasedWorkRunner.cs), [`ReportIndexAggregator.cs`](../../../src/Core/CrestApps.OrchardCore.Reports.Core/DataSources/ReportIndexAggregator.cs) |

### What the open pull requests change

- **PR #1558 Accounting Sync.** `AccountingSync` with an `IAccountingProvider` per outside package (`src/Abstractions/CrestApps.OrchardCore.AccountingSync.Abstractions` in that PR). It sends invoices, credit notes, voids and one kind of journal (release of prepaid revenue, between two account ids kept in its settings) and brings payments back onto the site's transactions. `AccountingMapping` maps a customer, an item or a tax code to the package's id; there is no chart of accounts mapping. It has its own queue, one entry per document and package, and its own catch-up for issued invoices its observer missed.
- **PR #1558 decision D-09** says the platform is the receivables subledger, and that the general ledger and revenue recognition stay in the accounting package. The maintainer's newer decision adds an optional ledger, and with it deferral schedules (10-P2-10). D-09 stays true for a site that uses Accounting Sync. 10-P0-4 records this so the two documents do not contradict each other.
- **PR #1558 `IPrepaidRevenueSource`** (in Accounting Sync) says which invoice lines are prepaid and how much was used per period. The ledger needs the same facts, so it becomes a second consumer. Its figures are worked out from the agreement as it is now, so the ledger keeps what it posted per period and posts only a difference (10-P7-2).
- **PR #1558 Expenses.** Expense reports with approval, categories with a free-text `GlCode`, reimbursement through payroll. Its plan leaves supplier invoices to the accounting system.
- **PR #1558 Inventory.** Suppliers as accounts, requisitions, purchase order approval, serial tracking, supplier price lists. Stock movements still carry no cost.
- **PR #1319** changes payment gates, limits and payment issue kinds, not the money types. **PR #1706** turns background tasks into Orchard Core jobs, so new background work here follows whichever pattern is on `main` when the item starts.

## 3. Gaps

- **G1. No books.** Accounts, dimensions, periods, balanced entries, statements and close do not exist (section 2, first row).
- **G2. No way to ask a record what money it has moved.** Observers and webhook events tell others *that* something happened, once, best effort, which is right for a receipt e-mail. Books also need history from before the feature was on, a replay, and a missed event found later (D12 compares each existing mechanism).
- **G3. No rule says which record speaks for the money.** One sale can be held by an order, an invoice, several transactions, a payment attempt, a payout and a bank line. The new books need one owner per money fact, for revenue and for cash, refunds and stored value as well (section 5.3).
- **G4. Processor fees and payouts are not recorded**, so a bank deposit from a card processor cannot be explained and processor clearing never returns to zero.
- **G5. A renewal billed by the gateway keeps no amount.** `SubscriptionRecordPaymentEventHandler` passes the amount and the gateway's transaction id on, and `DefaultSubscriptionLifecycleService` records only that the cycle was billed. A sign-up paid online is described by the subscription and its payment attempts alone, so the subscription must be a source of its own.
- **G6. Gift card and store credit activity has no id and no kind.** An entry has an amount, the balance after it, a localized reason text and sometimes a checkout session (store credit also a reference), so a program cannot tell a sale from a promotion, a correction or an expiry.
- **G7. No cost on stock movements**, so neither inventory value nor cost of goods sold can be worked out.
- **G8. No supplier bills**, so expenses and payables can enter only by hand.
- **G9. No bank statement data** and no reconciliation (section 2).
- **G10. Changed-since queries are missing for most sources.** `InvoiceIndex`, `CreditNoteIndex`, `OrderIndex`, `GiftCardIndex`, `StoreCreditAccountIndex`, `TaxReturnIndex`, `PayrollPayRunIndex` and `PayrollPayStatementIndex` have no modified-time column though their records keep the time (or an equivalent). `RegisterShift`, `VendorEarning`, `VendorPayout` and `Donation` keep no modified time at all. `TransactionIndex`, `PaymentAttemptIndex`, `PaymentRefundIndex`, `SubscriptionRecordIndex`, `CheckRecordIndex` and `DisbursementIndex` have one, and stock movements never change.
- **G11. Drill-down needs record sources** that do not exist for invoices, credit notes, payment attempts, pay runs, checks, disbursements and stock movements. Orders, transactions, subscriptions and work orders have one. The credit note page also has no display driver zone, as [issue #1725](https://github.com/CrestApps/CrestApps.OrchardCore/issues/1725) notes.
- **G12. Account codes are free text** in three places (payroll journal settings and the ledger code of a team here, expense categories in PR #1558) with nothing to check them against.

## 4. Definition of complete

"Automated" means a test in this repository runs it on every pull request; "sealed" means the held-back runner of S4 runs it and builders see only a score.

| # | Criterion | Who or what checks it |
| --- | --- | --- |
| A1 | Every posted entry has at least two lines, and its functional amounts sum to exactly zero in minor units. A single-currency entry also sums to zero in that currency. The store refuses any other entry | Automated, plus a verifier over a ledger of 1,000,000 entries that finds 0 violations |
| A2 | The trial balance sums to exactly zero for any book, date and dimension filter that keeps whole entries | Automated property test, at least 10,000 generated entries |
| A3 | No code path updates or deletes a posted entry or its lines. A correction is a linked reversal. A changed stored entry is found by the hash chain verifier | Automated (architecture test, verifier test with a planted change) |
| A4 | Each source event has exactly one current entry per book after: redelivery, two nodes at once, a crash before and after the save, the feature turned off and on, and a full replay. A replay of an unchanged history creates 0 entries | Automated on SQLite; PostgreSQL and SQL Server through S1 |
| A5 | An event whose signal is lost is found by the sweep and posted without anyone acting; no source event is left that is neither posted, ignored by a rule, nor shown as an exception | Automated, by dropping every signal in a simulated month |
| A6 | As of the last day of the reference month, asked days later and after later activity, the ledger's control account equals the owner's own balance on that day to the minor unit for receivables, payables, inventory, sales tax, payroll taxes, net pay owed, gift cards, customer credit and processor clearing, or each difference is listed with its record | Automated on S3; sealed on held-back companies |
| A7 | From any automatic entry a permitted user reaches its source in one click, and from the source its entries. A user who may not see the source sees the entry without its link or details | Playwright, plus a permission test per source kind |
| A8 | Exported to hledger's journal format, the books pass `hledger check --strict`, and hledger's own balance, income statement and balance sheet equal ours for every account and month | Automated in CI on the reference company |
| A9 | Statements for at least three sealed companies equal the expected statements prepared from the source documents by someone who did not build this | Sealed |
| A10 | No entry posts into a closed or locked period by any path (screen, import, API, recipe, worker). A race between posting and closing leaves either a posted entry in an open period or no entry | Automated concurrency test |
| A11 | A bank statement reconciles only when statement balance, plus deposits in transit, less outstanding payments, equals the ledger balance to the minor unit | Automated; one real statement by the accountant |
| A12 | Importing the same bank file twice, overlapping files, or a file after a Plaid sync of the same days adds each bank line once, or asks | Automated, per format |
| A13 | Closing a month needs every required check of the checklist and an approver who is not the preparer, unless the single-person setting is on | Automated and Playwright |
| A14 | On PostgreSQL and SQL Server with 1,000,000 entries (3,000,000 lines): a trial balance, a profit and loss with 12 monthly columns and a page of account detail each answer within 2 seconds at the 95th percentile, and posting keeps up with 50 events a second for an hour. These are targets to measure, not measured figures | Benchmark, recorded with the machine's description |
| A15 | With all new features off, a site has the same tables, menus, permissions, background work and responses as before, apart from the additive owner changes (index columns, a modified time, ids and kinds on balance entries, a payment record per renewal). The allowed differences are one list in the test, and each item that adds to it says so | Automated comparison of a tenant before and after |
| A16 | An accountant has signed every default posting table and the policy sheet, and has reviewed one full month kept in parallel with their own books | A named accountant; signature recorded in the policy document |
| A17 | Each money fact is posted by one record only. For every way to sell and settle in the ownership table of section 5.3, in every order of saving, the entries add up to one revenue, one tax and one movement of cash. Two sources that claim the same fact give one exception and no second entry | Automated: a scenario matrix run through the real services, plus a property test on claims |

## 5. Design and where the code goes

### 5.1 Owners and reuse

| Concept | Owner | Reuse ladder step |
| --- | --- | --- |
| What happened to money, in neutral terms (S6) | **Financial Events**, new small building block | New: no owner exists (D12), and it has many producers and two planned consumers, the ledger (10-P2-2) and sales tax return figures (10-P3-6) |
| Accounts, dimensions, periods, entries, posting rules, statements, close | **General Ledger**, new building block | New: no owner exists |
| Supplier bills and credits | **Payables**, new building block | New: Invoicing states that purchase documents are not its concept |
| Bank statement lines, feeds and file formats | **Banking**, new feature **Bank Statements** | Step 3: the bank account's owner gains the concept |
| Plaid as a bank feed | **Plaid** | Step 2: a provider for Banking's new seam |
| Processor payouts, fees and disputes in money | **Transactions** contracts, **Stripe** as first provider, in a feature of its own | Step 3 |
| Stock cost | **Inventory**, in a feature of its own | Step 3 |
| What a customer owes, aging, customer statements | **Transactions** and **Invoicing** (its receivables aging report, customer statements) | Step 1: read, compared, never copied |
| Departments, projects, customers, locations | Teams, Projects (PR #1558), Parties, Addresses and store locations | Step 1: referenced, never copied |
| Approvals, attachments, numbers, reports, exports, retries, rates, tax returns | Approvals, Attachments, Numbering, Reports, `WorkQueues`, Exchange Rates, Taxation | Steps 1 and 2 |

**Names.** The word "ledger" is taken. New types are `GeneralLedger...`, `LedgerAccount`, `JournalEntry` and `JournalLine`, never `Ledger`, `Transaction` or `Account` alone (an Account is an organization). `PayrollJournalEntry` keeps its name. The screen says "ledger account" wherever "account" could mean a customer. 10-P0-4 changes the catalog row "Money owed later" so "Keep another ledger" refers to receivables.

Projects and features:

```
src/Abstractions/CrestApps.OrchardCore.FinancialEvents.Abstractions   event model, source, signal, consumer contracts
src/Core/CrestApps.OrchardCore.FinancialEvents.Core                   event store, sweep, delivery queue
src/Modules/CrestApps.OrchardCore.FinancialEvents                     feature CrestApps.OrchardCore.FinancialEvents (category Finance, enabled by dependency only)
src/Abstractions/CrestApps.OrchardCore.GeneralLedger.Abstractions     records, contracts, permissions, feature ids
src/Core/CrestApps.OrchardCore.GeneralLedger.Core                     store, posting engine, balances, statements
src/Modules/CrestApps.OrchardCore.GeneralLedger                       features below
src/{Abstractions,Core,Modules}/CrestApps.OrchardCore.Payables[...]   supplier bills
```

General Ledger features: `CrestApps.OrchardCore.GeneralLedger` (manual books and statements), `.GeneralLedger.Posting` (automatic posting, depends on Financial Events), `.GeneralLedger.BankReconciliation` (depends on Banking: Bank Statements), `.GeneralLedger.Close`. The feature category is **Finance**, which exists. Each source's adapter lives in the source's own module, in a startup with `[RequireFeatures(FinancialEvents)]`, and references `FinancialEvents.Abstractions` only. No source knows the ledger, an account number, or a debit.

### 5.2 Decisions

| # | Decision | Why, and what was rejected |
| --- | --- | --- |
| D1 | **Optional and off by default.** Accounting Sync and the General Ledger are independent; a site may use either, both or neither. When both are on, the ledger's settings page says which one is the book of record, as chosen by the site. The two sets of books are never added together: Accounting Sync sends documents, never the ledger's entries, and a payment it brings back is an ordinary payment on a transaction, which the ledger posts once | Sites with outside software must see no change. Making the ledger an `IAccountingProvider` was rejected: that seam carries customers, items and documents and imports payments, and cannot express a balanced entry, a dimension or a period. Making Accounting Sync the feed was rejected: it would tie the ledger to an export module |
| D2 | **Sources are read, not trusted to push.** A source can describe the money events of a record at any time from the record itself. The existing observers only signal "this record may have changed" (`IInvoiceObserver`, `ITransactionEventHandler`, `ITransactionPaymentHandler`, `IOrderEventHandler`, `ICheckObserver`, `IDisbursementObserver`, `ITaxReturnObserver`) | The event ids are deterministic, so the feed can be replayed, back-filled from a cut-over date and repaired. An outbox row in each producer's unit of work was rejected as the primary path: it changes every money path of every producing module, costs writes on sites without books, and has nothing for history before the feature was on |
| D3 | **The ledger keeps what it posted from.** The received event is stored with a content hash. If the source later describes the same event id differently, an exception shows both; nothing is changed silently | Some sources mutate (a status, a note). Drift is a finding, not a correction |
| D4 | **Events carry roles, rules carry accounts.** A producer says "revenue, line 3, 40.00"; the posting profile says which account | The owner of the money knows what it is; the bookkeeper knows where it goes. Payroll's own journal codes stay for exports |
| D5 | **One entry per event and book, posted by one queue**, under one lock per book that also guards period changes | Gives A4 and A10 by construction. Parallel posting per account was rejected: it adds deadlocks and out-of-order numbers for throughput no target needs |
| D6 | **Accrual books only.** The ledger is kept on the accrual basis; a cash-basis profit and loss is a report worked out from it (10-P7-7, only if the accountant asks) | Two sets of postings would double every rule |
| D7 | **Book, not tenant, is the company.** Every record carries a `BookId`. A tenant starts with one book; an employer can be mapped to another (10-P4-6). Child tenants have their own books | Payroll already supports several legal employers in one tenant. Adding the key later would rewrite every row |
| D8 | **Index amounts are whole minor units (`long`)**; documents keep `decimal` | A trial balance must be exact in SQL on every database. The repository's aggregator documents that SQLite's sum of a decimal column can differ by a fraction of a cent and must then fall back to reading records. This is the exception to the catalog's advice against minor units, which concerns reading rows, not proving sums. Payroll's statement line index already does it (`AmountMinor`) |
| D9 | **Supplier bills are in, small**, after payroll and before stock | Without them expenses arrive by hand or only when paid. Leaving them to manual journals was considered: it works for a first month, so Phase 1 supports it, but gives no aging, no approval and no match to a purchase order |
| D10 | **Default behavior is shadow posting.** A new book posts to a preview until a person reviews it and turns posting on | A wrong rule is found before it is in the books, not after |
| D11 | **No AI posting.** AI tools may read under the caller's permissions (project 04 owns them). An entry prepared by AI is a draft that a person approves | Segregation of duties |
| D12 | **Financial Events is not a second event bus.** No producer raises a new event. A source reads its own record and answers one question: what money has this record moved, ever | Life-cycle observers say that something changed, once and without history; they stay, and are the signal. Webhook events (`invoice.issued`, `order.paid`) are payloads for outside systems that subscribe, sent from those observers, without accounts, sides, history or replay. Accounting Sync (PR #1558) queues whole documents for one outside package under its own keys. Rejected: a ledger that consumes webhooks (it inherits every missed event and cannot back-fill), and putting these contracts in `GeneralLedger.Abstractions` (sales tax return figures, and later Accounting Sync, would then depend on the ledger) |
| D13 | **One owner per money fact, enforced by claims.** Section 5.3 names the one record that posts each fact, and every amount carries the key of the fact it speaks for | A rule in documentation or in each adapter cannot be checked when several modules describe one sale. A claim is checked in the store, for every source, those written later included |

### 5.3 The financial event feed (S6)

This is the only path from a module's money to the ledger. Projects 01, 05 and 09 add or test event sources through it and do not write another posting or export path.

```csharp
public sealed class FinancialEvent
{
    public string EventId;            // "{SourceKind}:{SourceId}:{EventType}[:{part}]", the same every time it is described
    public string EventType;          // open string constant of the owner, such as "invoice.issued"
    public int SchemaVersion;
    public RecordRef Source;          // for drill-down and permission
    public string EntityKey;          // the legal entity when the source knows one ("Employer:{id}"), else null
    public DateOnly? AccountingDate;  // when the owner keeps a pure date (issue date, pay date); else the collector takes OccurredUtc's day in the site's time zone, once, when it first stores the event
    public DateTime OccurredUtc;
    public string Currency;
    public decimal? ExchangeRate;     // frozen on the source document, when it has one
    public string BaseCurrency;
    public string ReversesEventId;    // a void or a returned payment names what it undoes
    public bool IsTest;               // a test-mode payment is never posted
    public bool IsConfidential;       // the ledger shows totals and hides the detail
    public IList<FinancialEventAmount> Amounts;
}

public sealed class FinancialEventAmount
{
    public string ClaimKey;           // the money fact this amount speaks for, such as "Sale:Order:{id}" or "Attempt:{id}"
    public decimal? ClaimLimit;       // the most that fact can carry, such as what the attempt confirmed
    public string Role;               // "Receivable", "Revenue", "SalesTax", "ProcessorClearing"...
    public decimal Amount;            // signed; the owner's role descriptor says what a positive amount means
    public PartyRef? Party;
    public DateOnly? ServiceStart, ServiceEnd;
    public string LineRef;
    public IDictionary<string, string> Facts;   // what rules may test: product, category, tax jurisdiction, provider, method, pay code
    public IDictionary<string, string> Dimensions;
}

public interface IFinancialEventSource
{
    string Kind { get; }
    IReadOnlyList<FinancialEventTypeDescriptor> EventTypes { get; }                                   // roles and facts, for the rule editor
    Task<IReadOnlyList<FinancialEvent>> DescribeAsync(string sourceId, CancellationToken ct);          // everything this record has ever caused
    Task<FinancialEventSourcePage> ListChangedAsync(FinancialEventCursor cursor, int take, CancellationToken ct);
    Task<FinancialControlTotals> GetControlTotalsAsync(DateOnly asOf, CancellationToken ct);           // the owner's own balance at the end of that day, from its own records, never from financial events
}

public interface ISaleOwnerResolver { Task<SaleClaim> FindAsync(RecordRef sale, CancellationToken ct); }   // a module that takes a sale over answers for it (Invoicing, for an order or a transaction)
public interface IFinancialEventSignal { void Changed(string sourceKind, string sourceId); }           // after save, best effort
public interface IFinancialEventConsumer { string Name { get; } Task<FinancialEventOutcome> HandleAsync(FinancialEventRecord record, CancellationToken ct); }
```

Rules of the feed:

1. **Deterministic.** `DescribeAsync` uses only stored facts. It never uses the clock, today's exchange rate, today's tax rule, the site's time zone or a localized text as a fact, and leaves out what changes without moving money (a receipt number, a credit state). A part stored before it had an id gets one from its position and content.
2. **Balanced by role.** Each event's roles balance in the event's currency when the descriptor's natural sides are applied. A source contract test checks it, so a rule can choose accounts but cannot unbalance an entry.
3. **Signal, then sweep.** A signal queues a check of the record, and of the records it took a sale from (an invoice also signals its order and transaction). It is queued after the owner's save and never throws, because some order handlers run inside the order's unit of work. A sweep by modified time with an overlap finds what was missed, and a slower full pass per open period finds what the sweep missed. Both only call `DescribeAsync`: they insert unknown event ids, compare known ones (D3) and mark a stored one the record no longer describes (rule 4). Cursors are kept per source and consumer, so a consumer added later reads from the start. A source whose index or record keeps no modified time (G10) gets one, with a backfill, in the item that builds the source.
4. **Settling delay and supersession.** Events are delivered after a short delay (setting, default 10 minutes), because an order's invoice may be made after the order is saved. If a record no longer describes an event that was posted (the invoice now owns the revenue), the ledger posts a reversal linked to it, on the original's date while that period is open and otherwise as a late event, and notes why. The new owner's event waits until the old one is reversed.
5. **Delivery.** `FinancialEventRecord` is an `ILeasedWorkItem` per consumer. A unique database index on consumer and event id is the last guard against a repeat; `IndexMigrationSql` already builds one. It does not stop two different events about the same money: rule 6 does.
6. **One owner per money fact.** The table below names it. Each amount carries a claim key. The collector accepts an event only when, for each key, all live events belong to one owner and their amounts stay within the limit. When another owner holds the key, it asks that owner to describe its record again: if the fact is gone from it, the sale moved and rule 4 applies; if not, the newcomer is stored as a `DoubleClaim` exception that shows both records, and is not posted. The check runs under a lock per key, with an index on the key.
7. **Personal data.** Events hold ids and amounts, no names, addresses or notes. Erasing a person leaves the entry and removes the name where it is resolved.
8. **Cut-over.** Each book has a start date. Events dated before it are recorded as ignored, so a later question "why is this not in the books" has an answer. A later event that undoes or settles one of them (a void, a refund) has no entry to reverse: it posts its own amounts, against the opening balances.

**Who posts what.** "Silent" records hold the same money and describe nothing for that fact; a contract test per row proves it.

| Money fact | Posted by | Silent | Claim key |
| --- | --- | --- | --- |
| Sale: revenue, tax, discount | The first that exists of: the issued invoices, debit notes and credit notes of the sale; the order; the transaction, when no document or order stands behind it (a work order without Invoicing, an offline renewal); the subscription, for its own checkout and for cycles the gateway bills | The other records in that list, and every installment transaction that replaced another | `Sale:{root}`. The root is the order, work order, renewal or subscription period the documents were made from, else the invoice |
| Receivable raised | With the sale. An order raises it only for the part a transaction carries | The creation of the transaction, its take-over by an invoice, and its cancellation when a payment schedule replaces it | With the sale |
| Money received | The transaction's payment event when a transaction carries the payment; otherwise the order or subscription, from its succeeded attempts | The payment attempt by itself, the bank debit behind it, the charge item of a payout, the bank line | `Attempt:{id}`, up to what the attempt confirmed; a payment recorded by hand is `Transaction:{id}:{event}` |
| Gift card or store credit spent | The sale or payment it paid | The order's tender when the invoice's transaction records it, and the balance entry | `Tender:{checkout session}:{balance}` |
| Other balance changes | The balance entry, for the kinds granted, corrected and expired | The balance entry, for the kinds sold, returned and received as overpayment or from a credit note: the order, refund, payment or credit note posts those | `Balance:{account}:{entry}` |
| Money given back | The payment refund, to **refunds payable**, once it succeeded; an order refund given as store credit or put back on a gift card has no payment refund, so the order posts it | The order's refund list for the others, the transaction's refund events, the refund item of a payout | `Refund:{id}` |
| The sale taken back | The sale's owner: a credit note when documents own it, otherwise the refund | A credit note marked as refunded elsewhere moves no cash | `Sale:{root}` |
| Payment returned by the bank | The transaction's reversing event, otherwise the order's returned payments | The bank debit's return, the bank line | `Return:{attempt}` |
| Money paid out (pay, vendor, supplier, agency) | The disbursement; a check that belongs to no disbursement; a payment recorded outside Banking by its own module | The check of a disbursement, the vendor payout, the pay statement, a transfer item of a processor payout, the bank line | `Disbursement:{id}`, `Check:{id}` |
| Processor fee, payout, dispute money | The processor settlement (10-P3-5) | The order's dispute list | `Settlement:{provider}:{item}` |
| Bank line | Only what nothing else explains: a bank fee, or the move to the bank from a clearing account or cash in transit when a deposit matches its items (an ACH batch, a payout, a processor with no settlement source), as an entry a person accepts | Otherwise it is matched, never posted | `BankLine:{id}` |

Refunds payable closes by itself: a refund debits it and the sale taken back credits it. A refund that no credit note followed stays there as a listed item, instead of being guessed as a sales return and posted again when the credit note arrives.

When documents own a sale made from an order, each line keeps the role of its order line: a gift card sold is a gift card liability, not revenue, a vendor's product is owed to the vendor, and a donation keeps its campaign and restriction. Invoicing knows none of this, so the order's module gives the role, by the document line's source, through a contract of the feed.

No consumer means no feed: with Financial Events off no source startup runs, and with it on nothing is collected until a consumer registers. Accounting Sync keeps its document export. If a site later wants journals for what Accounting Sync does not send (payroll, stock), it becomes a second `IFinancialEventConsumer` that calls its provider's `CreateJournalAsync`; 10-P2-9 leaves that seam documented and does not build it.

### 5.4 Ledger records

Documents live in the YesSql collection `GeneralLedger`; settings-like records are catalog records with recipe and deployment steps.

| Record | Main fields | Notes |
| --- | --- | --- |
| `LedgerBook` | Name, functional currency, fiscal calendar, start date, posting mode (`Preview`, `Automatic`), book of record flag, control account roles | Functional currency cannot change after the first entry |
| `LedgerAccount` | Number, name, type (`Asset`, `Liability`, `Equity`, `Revenue`, `Expense`), subtype, normal side, parent, currency restriction, control role, statement section, cash flow class, active | An account with entries is deactivated, never deleted. A control account refuses manual lines unless the person has the extra permission |
| `LedgerDimension` | Key, source kind, required on which account types | Indexed slots: party, department, location, project and two the site names |
| `FiscalCalendar`, `FiscalPeriod` | Year, number, start, end, state, state history; optional adjustment period 13 | States `Future`, `Open`, `SoftClosed`, `Closed`, `Locked` through `TransitionTable` |
| `JournalEntry` | Book, number, kind (`Manual`, `Automatic`, `Opening`, `Reversal`, `Adjustment`, `Revaluation`, `Closing`), entry date, period, description, source event id and revision, profile version, reverses/reversed by, preparer, approver, posted time, content hash, previous hash, lines | Immutable once posted. A draft is a different record, `JournalDraft`, so immutability needs no exception |
| `JournalLine` (in the entry) | Account, signed functional amount, signed transaction amount and currency, rate and its source, party, dimensions, memo, line reference | At most 1,000 lines per entry; a larger event is split by a stable rule |
| `PostingProfile` | Versions with an effective date, state (`Draft`, `Approved`, `Retired`), rules | An approved version is never edited; a change is a new version |
| `LedgerPeriodBalance` | Book, period, account, currency, dimensions, debits, credits | Written when a period closes, deleted when it reopens. Open periods are summed from lines, so posting never contends on a balance row |
| `ControlTotalSnapshot` | Role, day, owner's balance, ledger balance, time taken, differences | Taken nightly and at close |

Indexes: `JournalEntryIndex` (one row per document; unique on book and number, and on book, source event id and revision; an entry with no source event stores its own id there, because a unique index on SQL Server holds one null only), `JournalLineIndex` (one row per line; amounts in minor units; ordered for book, account, date), `LedgerPeriodBalanceIndex`. The multi-row index joins the list in the index declaration guard.

**Posting flow** (`IJournalPostingService.PostAsync`, the only writer): take the book lock; read the period; refuse unless its state allows the entry kind; check balance, accounts, currency, required dimensions and control account rules; take the number from `INumberSeries` in the same unit of work; compute the hash over the canonical content and the previous entry's hash; save and commit the entry before the lock is released. The leased queue settles its items in a session of its own, so the entry is saved first and the event record is completed after it. A crash before the save leaves nothing; a crash between the two leaves a second delivery that finds the unique row and completes. The worker claims up to 100 events and posts them under one lock and one save; when that save fails it posts them one at a time, each in a new scope because a failed save spoils the session, so one bad event never holds the others. This needs the queue itself, not `LeasedWorkRunner`, which gives each item a scope of its own.

**Currency.** Transaction amounts are kept as they are. The functional amount uses the source document's frozen rate when its base currency is the book's; otherwise `IExchangeRateService` on the accounting date. Totals are converted once and split with `Money.Allocate`, so the control account line equals the converted document total and rounding lands on one named line. No rate means an exception, never a rate of 1. Until 10-P7-3 a payment is converted at the rate of what it pays, so receivables return to zero and no gain or loss is shown; 10-P7-3 adds it.

**Late events.** An event dated in a soft-closed period goes to the exceptions page for a person to post or move. One dated in a closed period posts on the first day of the next open period, keeps its original date and appears on the close report as posted late. The site can choose to hold these too.

**Tamper evidence.** A nightly job and a button verify the hash chain and the unique numbers. It proves that a stored entry changed; it does not stop a database administrator from rewriting the whole chain. The close package prints the last hash of the period, so a copy outside the system can prove more.

### 5.5 Posting rules

A rule is data: event type, role, conditions on facts (`ConditionRule`), an account or an account lookup (by tax jurisdiction, product category, provider, pay code, bank account), and dimension mapping. The most specific match wins; two equal matches are refused when the version is approved. The editor shows a live preview: pick a real record and see the entry it would make.

A role without a match is an exception; it never goes to a suspense account silently. A site may choose a suspense account per role, and the close checklist then requires its balance to be zero.

Changing a rule affects new events. **Repost** reverses and posts again with a newer version, only for entries in open periods, as revision 2 of the same event.

### 5.6 Subledger reconciliation

`GetControlTotalsAsync` returns the owner's balance from the owner's records (open balances of transactions, balances of gift cards, quantity times cost of stock), never from financial events; otherwise the report would compare the feed with itself. A month is closed days after it ended, so the balance is asked **as of a day** and worked out from the owner's own dated history (timeline, balance activity, movements). An owner that cannot answer for a past day says so; the nightly snapshot of that day is used and the report says that too. The report shows owner balance, ledger balance, difference, and the reasons it can name: events waiting, exceptions, late postings, entries typed on the control account, payments taken in test mode, and records whose event drifted.

### 5.7 Default posting tables

**Every row is a draft for an accountant to sign (10-P0-1). Until a table is signed, its profile version cannot be marked approved.** Account names, not numbers, are used here; the shipped chart gives numbers. "Clearing" is the processor or bank clearing account of the payment method. Each row is posted by the owner named in section 5.3. Tax means tax collected for a jurisdiction.

**Invoicing and receivables**

| Source event | Debit | Credit | Sign-off |
| --- | --- | --- | --- |
| Invoice issued | Accounts receivable (total) | Revenue per line (net), sales tax payable per jurisdiction, charges income, rounding | ☐ |
| Invoice line for a service period after the invoice date, or for prepaid work (block hours, retainer, 10-P7-2) | (in the row above) | Deferred revenue instead of revenue, then released by schedule, or by use for prepaid work | ☐ |
| Deposit (prepayment) invoice issued | Accounts receivable | Customer deposits | ☐ |
| Deposit deducted on the final invoice | Customer deposits | Reduces the receivable of the same entry | ☐ |
| Late fee or other debit note issued | Accounts receivable | Late fee income, or revenue by line | ☐ |
| Invoice voided | Reversal of the issue entry, on the void date | | ☐ |
| Credit note, reduces the balance | Sales returns (deferred revenue for the part not released yet), sales tax payable | Accounts receivable | ☐ |
| Credit note, refund or refunded elsewhere | Sales returns, sales tax payable | Refunds payable | ☐ |
| Credit note voided | Reversal of its entry, on the void date | | ☐ |
| Credit note on a deposit (prepayment) invoice | Customer deposits | Accounts receivable, or refunds payable | ☐ |
| Credit note for a discount taken at the order's checkout | Sales discounts, sales tax payable | Accounts receivable | ☐ |
| Credit note, customer credit | Sales returns, sales tax payable | Customer credit | ☐ |
| Payment recorded | Clearing (online), undeposited funds (cash, check), bank (transfer), customer credit (paid with credit), gift card liability (a gift card tender) | Accounts receivable | ☐ |
| Paid above the balance | Same as payment | Customer credit | ☐ |
| Early payment discount | Sales discounts | Accounts receivable | ☐ |
| Waiver or adjustment with no credit note | Sales allowances | Accounts receivable | ☐ |
| Write-off | Bad debt expense, or allowance for doubtful accounts | Accounts receivable | ☐ |
| Write-off reinstated, payment recorded in error | Reversal of that entry | | ☐ |
| Payment returned by the bank | Accounts receivable | Where the money is now: clearing, undeposited funds, or the bank once it was deposited or moved | ☐ |
| Refund succeeded | Refunds payable | Clearing | ☐ |
| Sale taken back with no document (a transaction or an order owns it) | Sales returns, sales tax payable | Refunds payable | ☐ |
| Transaction canceled with no document behind it | Reversal of its sale; nothing when a payment schedule replaced it | | ☐ |

**Orders, point of sale and stored value** (only when no invoice owns the sale)

| Source event | Debit | Credit | Sign-off |
| --- | --- | --- | --- |
| Order checked out (status `Paid`, also when it is owed) | Clearing per payment, gift cards, customer credit, receivable for the part a transaction carries | Revenue per line, shipping income, sales tax payable | ☐ |
| Physical goods, when the site recognizes at shipment | As above | Customer deposits, moved to revenue when shipped | ☐ |
| Gift card sold | (in the row above) | Gift card liability | ☐ |
| Gift card or store credit given free | Promotion expense | Gift card liability or customer credit | ☐ |
| Gift card expired, where the law allows it | Gift card liability | Breakage income | ☐ |
| Order refunded | Sales returns, sales tax payable | Refunds payable (paid back through a payment refund), gift card liability or customer credit | ☐ |
| Point of sale shift closed, cash short or over | Cash over and short (short) | Cash drawer; sides swap when over | ☐ |
| Cash moved in or out of a drawer | Undeposited funds, petty cash or the account chosen | Cash drawer; sides swap for cash in | ☐ |
| Card tips declared on a closed shift | Clearing | Tips payable, paid through payroll. Cash tips the staff keep have no entry | ☐ |
| Subscription sign-up paid at its own checkout, and each renewal the gateway bills | Clearing | Revenue or deferred revenue, sales tax payable | ☐ |

**Processor, tax and marketplace**

| Source event | Debit | Credit | Sign-off |
| --- | --- | --- | --- |
| Processor fee | Payment processing fees | Clearing | ☐ |
| Processor payout | Cash in transit, which the bank match moves to the bank (10-P6-5) | Clearing | ☐ |
| Dispute opened | Disputed payments | Clearing | ☐ |
| Dispute lost / won | Dispute losses / clearing | Disputed payments | ☐ |
| Sales tax return filed, difference to the amount collected | Sales tax payable | Other income, or the opposite | ☐ |
| Sales tax paid | Sales tax payable | Bank | ☐ |
| Marketplace sale, site acts as agent | (part of the order entry) | Payable to vendors (net), commission revenue | ☐ |
| Vendor payout | Payable to vendors | Clearing or bank | ☐ |
| Donation, unrestricted / restricted to a campaign | (part of the order entry) | Contributions without / with donor restrictions, with the campaign as a dimension | ☐ |

**Payroll and banking** (one entry per pay run and employer, grouped by account and department)

| Source event | Debit | Credit | Sign-off |
| --- | --- | --- | --- |
| Pay run processed: earnings | Wages expense; tips payable for tips the register declared | Net pay owed | ☐ |
| Employee taxes and deductions | Net pay owed | Payroll taxes payable, deductions payable | ☐ |
| Employer taxes and contributions | Payroll tax expense, benefits expense | Payroll taxes payable, benefits payable | ☐ |
| Reimbursement on a statement | Employee reimbursements payable when Expenses owns the claim, otherwise the expense | Net pay owed | ☐ |
| Statement voided | Reversal of that statement's share, on the reversal's date | | ☐ |
| Net pay by check or deposit | Net pay owed | Bank | ☐ |
| Payroll tax deposit, garnishment or benefit payment | The matching payable | Bank | ☐ |
| Check written by hand | The account the writer picks; no pick is an exception | Bank | ☐ |
| Check voided, disbursement returned or failed after posting | Reversal on the void or return date | | ☐ |

**Payables, expenses and stock**

| Source event | Debit | Credit | Sign-off |
| --- | --- | --- | --- |
| Bill approved | Expense or asset per line, goods received not invoiced (matched lines), recoverable tax | Accounts payable | ☐ |
| Supplier credit | Accounts payable | The bill's accounts | ☐ |
| Bill paid | Accounts payable | Bank, purchase discounts | ☐ |
| Expense report approved, paid personally / by company card | Expense by category, recoverable tax | Employee reimbursements payable / company card payable | ☐ |
| Stock received | Inventory at purchase cost | Goods received not invoiced | ☐ |
| Bill price differs from receipt price | Inventory for what is left, cost of goods sold for what is sold | Goods received not invoiced | ☐ |
| Stock sold / returned to stock | Cost of goods sold / inventory | Inventory / cost of goods sold | ☐ |
| Stock counted or adjusted | Inventory adjustments | Inventory; sides swap for a gain | ☐ |
| Stock used on a job | Job materials | Inventory | ☐ |
| Stock transferred | No entry; the location dimension moves when the site tracks inventory by location | | ☐ |

**Ledger's own entries:** opening balances against opening balance equity; accrual and its automatic reversal; deferral release; unrealized currency gain or loss (reversed on the first day of the next period) and realized gain or loss at settlement; year-end close of revenue and expense to retained earnings. ☐

### 5.8 Bank lines and reconciliation

Banking gains `BankStatement` (account, period, opening and closing balance, source) and `BankStatementLine` (account, booking and value date, signed amount, currency, description, counterparty text, bank reference, check number, pending flag, provider id, occurrence, state), with `IBankFeedProvider` (Plaid), `IBankStatementFormat` (`Csv`, `Ofx` including QFX, `Camt053`, `Bai2`, `Mt940`) and `IBankStatementImportService`. Banking stores and de-duplicates; it does not know the ledger.

**De-duplication.** The provider or bank id is the key when the format gives one. Otherwise the key is account, booking date, amount, normalized description and the count of equal lines on that day, so two real equal purchases stay two. A line that matches one from another source by amount and near date is shown as a possible duplicate for a person to decide. Pending lines are shown and never matched; Plaid replaces a pending line when it posts.

**Matching** (in the ledger's feature) proposes, in order: a check number and amount; a payout or batch id; one exact amount in a date window; several entries that sum to one line (bounded search); a saved rule. Rules can propose a new entry (a bank fee) but a person confirms until the rule is marked automatic. A match can be undone until its reconciliation is completed.

**Reconciliation** is per bank account and statement: opening balance equals the last completed closing balance, the person matches or explains lines, and **Complete** is available only at zero difference. Completing it marks cleared checks through `ICheckService.ClearAsync`.

### 5.9 Permissions and separation of duties

`ViewGeneralLedger`, `ViewLedgerStatements`, `PrepareJournals`, `ApproveJournals`, `PostToControlAccounts`, `ManageLedgerAccounts`, `ManagePostingRules`, `ApprovePostingRules`, `ReconcileBankAccounts`, `ClosePeriods`, `ReopenPeriods`, `LockPeriods`, `ExportGeneralLedger`, and for Payables `ManageBills`, `ApproveBills`, `PayBills`. Reopening and locking are security critical. `ViewGeneralLedger` never implies a source permission; drill-down asks the source's `IRecordSource`.

The preparer of an entry, a rule version, a bill or a close does not approve it. A setting for a company of one turns the rule off, is audited, and is printed on the close package. Sample roles ship as a recipe: bookkeeper, controller, auditor (read only).

### 5.10 Screens

One admin menu, **Accounting**: Overview, Journal entries, Chart of accounts, Bank reconciliation, Bills, Period close, Exceptions, Setup. Statements are under **Reports** in a new category **Accounting**. All lists and forms follow the admin index, form and casing rules of [`AGENTS.md`](../../../AGENTS.md). Entry dates are pure dates and are not converted; posting times are shown in local time.

## 6. Work

A phase can ship when its exit check passes. Items are listed by number; `needs` decides the order. Phase 1 is useful alone: a bookkeeper can keep books by hand. New background work uses Orchard Core jobs if PR #1706 is merged when the item starts, otherwise `IBackgroundTask`. `X.` below stands for `CrestApps.OrchardCore.X.`.

### Phase 0: policy and the event contract

Goal: agree on what must be posted before anyone writes a rule. Entry condition: none. Exit check: contract tests pass; an accountant is named or the posting tables are marked "draft, unsigned" in the product. 10-P0-6 and 10-P0-7 may follow later, but before the phases that use them (3, and 4 and 5).

- [ ] **10-P0-1 Accounting policy sheet and review package** (size S; needs none)
  - Build: `docs/engineering/general-ledger/accounting-policy.md` with the posting tables of 5.7 as a form (row, question, default, accountant's answer, date), and ten worked examples as journals: invoice with tax and discount, deposit and final invoice, partial payment, write-off and recovery, returned bank debit, order with gift card, gateway payout with fees, pay run, foreign currency invoice paid at another rate, annual service billed in advance.
  - Checks: every example balances by script; every event type of 5.7 has a row; no figure is taken from a real business.
- [ ] **10-P0-2 Financial event contracts** (size M; needs 10-P0-4)
  - Build: `FinancialEvents.Abstractions`: the types of 5.3, `FinancialEventTypeDescriptor` with natural sides per role, shared role constants, `AddFinancialEventSource<T>()`, `AddFinancialEventConsumer<T>()`, `SaleOwner` with `ISaleOwnerResolver` (rule 6: who owns a sale, asked of the modules that can take it over, so Orders needs no reference to Invoicing), claim keys as shared constants, the contract by which a sale's module gives a document line its role (5.3), and `IFinancialEntityBookResolver`; a reusable `FinancialEventSourceContractTests<TSource>` base in the test project.
  - Checks: the base class proves determinism (describe twice, and in another culture and time zone), balance by role, a claim key on every amount of cash and revenue, unique ids and no personal data fields, against a fake source; `SaleOwner` is tested for all combinations of invoice, order, transaction and subscription.
- [ ] **10-P0-3 Event store, sweep and delivery** (size L; needs 10-P0-2)
  - Build: `FinancialEvents.Core` and the module: `FinancialEventRecord` (event JSON, hash, consumer, state `Waiting`, `Delivered`, `Ignored`, `Exception`, `Superseded`), index with the unique constraint, `FinancialEventCollector` (signal, sweep with overlap, full pass), cursors per source, the claim index and its check (rule 6), delivery through `ILeasedWorkQueue`, settling delay, drift detection, telemetry.
  - Checks: dropped signals are found; two collectors at once store one record; a cursor never passes a record saved during the sweep; a changed description raises drift and keeps the first content; two sources that claim one fact, in either order and at the same moment, leave one accepted event and one `DoubleClaim`; shares of one payment are accepted up to what it confirmed and not beyond; a consumer added after events were collected gets them from the start; a dead-lettered item can be retried; with no source registered the job does nothing.
- [ ] **10-P0-4 Catalog, decision records and guards** (size S; needs none)
  - Build: rows for Financial Events, General Ledger, Payables and Bank Statements in [`building-blocks.md`](../building-blocks.md); the "ledger" naming note; a note beside the invoicing plan's out-of-scope line and, once merged, beside D-09 of the PSA plan, that the ledger is optional; an architecture test that no project other than `GeneralLedger.*` references `GeneralLedger.Core` and that sources reference only `FinancialEvents.Abstractions`.
  - Checks: existing layering and feature id guards pass; the new guard fails on a planted reference.
- [ ] **10-P0-5 Golden postings: invoicing and receivables** (size M; needs 10-P0-1, 10-P0-2)
  - Build: `tests/fixtures/general-ledger/` with a loader, a file format (source facts, expected journal lines) and the cases of the first table of 5.7, written by someone who will not build the sources, with a manifest of file hashes as PR #1558 does for its fixtures. It includes the one-sale cases of 10-P2-5 and 10-P3-1.
  - Checks: a loader test validates shape and balance and fails on a planted unbalanced case; the author and reviewer are named in the pull request; later items may not change a fixture without the author's or accountant's review.
- [ ] **10-P0-6 Golden postings: orders, stored value, processors and tax** (size M; needs 10-P0-5)
  - Build: the cases of the second and third tables of 5.7, by the same rule of authorship.
  - Checks: as 10-P0-5; every row of the two tables has at least one case.
- [ ] **10-P0-7 Golden postings: payroll, banking, payables and stock** (size M; needs 10-P0-5)
  - Build: the cases of the fourth and fifth tables of 5.7, by the same rule of authorship. Pay statements come from the fixtures Payroll already has.
  - Checks: as 10-P0-5; every row of the two tables has at least one case.

### Phase 1: manual books and statements

Goal: a bookkeeper opens books, enters journals and gets statements. Entry condition: 10-P0-4. Exit check: a sample company of 200 hand-entered journals produces a balance sheet that balances, equal to hledger's.

- [ ] **10-P1-1 Module, books and permissions** (size M; needs 10-P0-4)
  - Build: the three General Ledger projects, manifest and feature ids, `LedgerBook` with store, settings page, permissions of 5.9, sample roles recipe, targets and solution entries, module README.
  - Checks: the feature turns on and off cleanly in an integration test; currency change is refused after an entry exists; a tenant without the feature is unchanged (A15 harness starts here).
- [ ] **10-P1-2 Chart of accounts** (size M; needs 10-P1-1)
  - Build: `LedgerAccount`, tree list, editor, recipe and deployment steps, CSV import and export through `CsvReader` and `CsvWriter`, two starter charts as recipes (services, retail with stock) and one for a nonprofit, control roles, and an optional link from a ledger account to one of the business's bank accounts (a startup gated on Banking: Bank Accounts).
  - Checks: unique number per book; no cycle; type cannot change once used; used account cannot be deleted; a bank account links to one ledger account per book; charts import twice without duplicates. Journey: create a chart from a starter and add an account.
- [ ] **10-P1-3 Fiscal calendars and periods** (size M; needs 10-P1-1)
  - Build: `FiscalCalendar` (calendar months, any start month, 4-4-5, custom), period generation, the state table, state history, period 13.
  - Checks: periods cover each day once, leap years included; 52 and 53 week years; every allowed and refused state change; 4-4-5 examples from the fixture.
- [ ] **10-P1-4 Journal entries and the posting service** (size L; needs 10-P1-2, 10-P1-3)
  - Build: `JournalEntry`, `JournalLine`, indexes with minor units, `IJournalPostingService`, `ReverseAsync`, number series, book lock, hash chain and `LedgerIntegrityVerifier`.
  - Checks: A1 to A3 and A10 as unit, property and two-session integration tests; a failed save consumes no number; two manual entries in one book save on SQL Server; a reversal of a reversal is refused; zero, two and three decimal currencies; a planted database edit is found.
- [ ] **10-P1-5 Dimensions** (size M; needs 10-P1-4)
  - Build: `LedgerDimension` with sources for teams, store locations, parties, project (through `RecordRef`) and two site-defined lists; required dimensions per account; dimension columns in the line index.
  - Checks: a missing required dimension is refused with the field named; a renamed team keeps its history; statements filtered by department plus "none" add up to the total.
- [ ] **10-P1-6 Journal screens and approval** (size L; needs 10-P1-4, 10-P1-5)
  - Build: `JournalDraft`, line editor with running difference on the Resources repeater, attachments, approval type `JournalEntry`, post, reverse, copy, list with filters, read-only entry page with links to its reversal.
  - Checks: preparer cannot approve; limits by amount through an approval policy; a posted entry has no edit route. Journey: draft, submit, approve as another user, post, reverse, at desktop and phone width.
- [ ] **10-P1-7 Opening balances and journal import** (size M; needs 10-P1-6)
  - Build: import of balances and of journals from CSV and Excel into drafts, with a preview of errors per row; cut-over wizard (start date, balances, proof against the old trial balance).
  - Checks: unbalanced files import nothing; the same file twice is refused; opening balance equity returns to zero for a balanced trial balance. The comparison of the opening receivable with Transactions comes with 10-P2-6.
- [ ] **10-P1-8 Balances** (size M; needs 10-P1-4, 10-P1-5)
  - Build: `ILedgerBalanceReader` (balance at a date, movement over a range, by account, currency and dimension) on `ReportIndexAggregator` or an extension of it for whole-number sums; `LedgerPeriodBalance` written and removed with period state.
  - Checks: results with and without period balances are equal for 10,000 generated entries; reopening a period removes its balances; no query reads entry documents.
- [ ] **10-P1-9 Statements** (size L; needs 10-P1-8)
  - Build: trial balance, general ledger detail (paged, running balance), profit and loss, balance sheet with current-year earnings, as `IReport`s with comparative periods, percent of revenue, dimension columns and drill-down; statement layouts as data; the **Accounting** report category.
  - Checks: assets equal liabilities plus equity on every date tested, mid-year included; CSV, Excel and PDF show the same totals as the page; negative numbers and empty periods. Journey: open a profit and loss, drill from a figure to an entry.
- [ ] **10-P1-10 Plain-text export and independent replay** (size M; needs 10-P1-9)
  - Build: `ILedgerExportFormat` with `HledgerJournal` and `Csv`; a CI step that downloads a pinned hledger release, checks its hash and compares monthly balances per account. The tool is a test tool only: not referenced, not shipped.
  - Checks: A8 on the sample company; a planted one-cent error in the export fails the step; account names with special characters survive.
- [ ] **10-P1-11 Audit trail, workflows, data sets and docs** (size M; needs 10-P1-6)
  - Build: Audit Trail events for accounts, periods, drafts, posting and exports; workflow events (entry posted, period state changed); **Journal lines** and **Ledger accounts** data sets; `src/CrestApps.Docs` page "General ledger".
  - Checks: each permission sees only its data set; every state change has an audit event with who and why; workflow and recipe schema guards pass.

### Phase 2: posting from invoicing and payments

Goal: issued invoices and their payments post by themselves. Entry condition: Phase 1 through 10-P1-9, and 10-P0-3. Exit check: a generated month of 1,000 invoices, some with deposits, schedules, credit notes and service periods over several months, posts with receivables equal to Transactions as of the month's end, deferred revenue equal to its schedules, and no exception left.

- [ ] **10-P2-1 Posting profiles** (size L; needs 10-P1-5, 10-P0-2)
  - Build: `PostingProfile` with versions, rule matching, approval, editor built from event descriptors, recipe and deployment steps, default profile as a recipe with each rule's sign-off state, preview on a real record.
  - Checks: ambiguity is refused at approval; most specific match; an approved version cannot change; unsigned defaults show a warning and cannot be approved as signed; the preview is tested with the fake source of 10-P0-2, because the first real source comes with 10-P2-4. Journey: create a version, change one rule, approve it as another user.
- [ ] **10-P2-2 Posting engine and exceptions** (size L; needs 10-P2-1, 10-P0-3)
  - Build: `LedgerFinancialEventConsumer`, conversion and rounding, late event rules, supersession, repost, exceptions list with fix and retry, ledger health on the overview.
  - Checks: A4 with faults injected before and after the save; missing rate, missing rule, inactive account and closed period each give their own exception; a void or return delivered before the event it reverses waits for it, unless that event is before the start date (rule 8); test-mode events are ignored; a replay creates 0 entries.
- [ ] **10-P2-3 Owner changes for invoicing** (size M; needs none)
  - Build: `ModifiedUtc` in `InvoiceIndex` and `CreditNoteIndex` with a `ResumableStep` backfill, record sources for invoices and credit notes, a `DetailAdmin` display zone on the credit note page (coordinate with issue #1725).
  - Checks: the migration is additive and passes the guard; the backfill resumes after a stop; existing Invoicing tests pass unchanged.
- [ ] **10-P2-4 Invoicing source** (size M; needs 10-P2-2, 10-P2-3, 10-P0-5)
  - Build: `InvoiceFinancialEventSource` in the Invoicing module: issued, voided, credit note issued and voided, deposits, debit notes, service periods; Invoicing's `ISaleOwnerResolver`, which answers for an order, a work order, a renewal and a transaction through the document's source and `InvoiceTransactionLink`. The receivable's control total is not here: Transactions owns the balance (10-P2-5).
  - Checks: source contract tests; golden rows of the first table; inclusive-tax prices, compound tax, exempt lines, cash rounding, a replacement invoice, a void after the cut-over of an invoice issued before it. Journey: change the revenue account of one product category and preview it on a real invoice.
- [ ] **10-P2-5 Transactions source** (size L; needs 10-P2-4)
  - Build: `TransactionFinancialEventSource` over timeline events and `PaymentRefund`: payment by method, credit, adjustments (skipping those that name a credit note), write-off, reversal, returned payment, refund, cancellation; receivables that no document or order owns (work orders without Invoicing, offline renewals); the receivable's control total as of a day, from the timeline. A payment or refund whose sale has no source yet (an order without an invoice, until 10-P3-1) is left out, not posted.
  - Checks: golden rows; one checkout payment that settles three transactions posts once per share and totals the payment; an invoice that takes over an order's transaction; an invoice split into a payment schedule keeps one receivable while the first transaction is canceled and four new ones appear; a refund with its credit note before, after or never posts one cash movement and at most one sales return, and the last case is listed under refunds payable; events stored without an id describe the same way twice.
- [ ] **10-P2-6 Control totals and the receivables report** (size M; needs 10-P2-2, 10-P2-5)
  - Build: snapshots, the reconciliation report framework of 5.6, the receivables report as of a day, and the opening receivable of the cut-over compared with Transactions. It links to Invoicing's receivables aging report and builds no aging of its own.
  - Checks: planted differences (a dropped event, a manual line on the control account, a drifted record, a late event, a payment taken in test mode) are each named correctly; a report for last month's end is the same before and after a payment recorded today; no planted difference is reported as "unknown".
- [ ] **10-P2-7 Drill-down both ways** (size M; needs 10-P2-2, 10-P2-3)
  - Build: source link on entries through `IRecordDirectory`; a **Ledger entries** section added with display drivers on invoice, credit note and transaction pages, registered by the General Ledger module through each owner's contracts.
  - Checks: A7 for each kind; the section is absent with the feature off and for a user without `ViewGeneralLedger`. Journey: invoice to entry and back.
- [ ] **10-P2-8 Preview mode and backfill** (size M; needs 10-P2-2)
  - Build: preview postings kept apart from the books, comparison page, "turn on posting" with a backfill from the start date that shows progress and can be stopped and resumed.
  - Checks: preview never appears in a statement; the backfill of 100,000 events resumes after a stop without a duplicate; turning posting off stops new entries and loses nothing.
- [ ] **10-P2-9 Alignment with Accounting Sync** (size S; needs 10-P2-4, PR #1558 merged)
  - Build: move `IPrepaidRevenueSource` and `PrepaidUsage` to `Invoicing.Abstractions` and keep Accounting Sync working; the book of record notice; docs that explain when to use which.
  - Checks: Accounting Sync tests pass unchanged; with both features on, one invoice makes one export and one entry, and a payment brought back from the outside package makes one entry.
- [ ] **10-P2-10 Deferral schedules** (size L; needs 10-P2-4, 10-P2-6)
  - Build: `DeferralSchedule` from the service dates of a posted event (daily or monthly split with `Money.Allocate`), release run that posts each period once, waterfall report, change and early end, credit note effect, reconciliation of the deferred revenue account. It works from event amounts, so renewals (10-P3-4) and supplier bills (10-P5-4) use it without a change here.
  - Checks: released plus remaining equals the original for every schedule; an annual invoice from the 15th; cancellation midway; a void after two releases leaves deferred revenue and revenue at zero; a service billed before the start date gets a schedule for its unreleased part, to match the opening balance; a release run twice posts once; the deferred revenue account equals the sum of schedules.

### Phase 3: orders, stored value, processors and sales tax

Goal: a store's sales, liabilities and payouts are in the books. Entry condition: Phase 2 exit check. Exit check: on the reference store, gift cards, customer credit, tax and processor clearing equal their owners.

- [ ] **10-P3-1 Orders source** (size L; needs 10-P2-5, 10-P0-6)
  - Build: modified-time column on `OrderIndex` with backfill; `OrderFinancialEventSource` (checked out, refunded, canceled, returned payment, disputes as facts, tenders, deferred part to receivables), revenue on payment. It describes a sale only when `SaleOwner` says no document owns it, and marks a sale as test when its attempts ran in test mode.
  - Checks: golden rows; discounts, bundles and inclusive tax add up to the order total. The one-sale matrix (A17) runs through the real services: no invoice; invoice before payment; invoice made after payment from an accepted estimate; on account; paid partly by card and partly on account; shipping added at checkout (debit note); a coupon at checkout (credit note); a gift card and a card together; refunds to the card, to store credit and to the gift card. Each gives one revenue, one tax and one cash total, in every order of saving. A gift card on an order that an invoice owns (on account, or a sent draft order) posts a liability and no revenue.
- [ ] **10-P3-2 Gift cards and store credit** (size M; needs 10-P3-1)
  - Build: additive `Id` and `Kind` (sold, granted, spent, returned, corrected, expired, received as overpayment) on `BalanceLedgerEntry`, set by every caller; old entries get kind `Unknown` and an id derived from their time and amounts, never from their place in the list, which changes when they are archived; a modified-time column on the two balance indexes; sources that post only what no sale, payment or refund posts (section 5.3); sources and control totals as of a day that also read archived entries.
  - Checks: `BalanceLedgerTests` fixes the stored fields of an entry on purpose, so its expected list changes in this pull request and the reason is given; old records still read; no caller leaves the kind empty (guard test); a gift card spent on an order moves the liability once; an entry keeps its id after it is archived; the liability equals the sum of balances after 10,000 random operations.
- [ ] **10-P3-3 Point of sale source** (size M; needs 10-P3-1)
  - Build: a modified time on `RegisterShift` and its index; shift close, over and short, cash in and out with a reason mapped to an account, card tips declared on the shift, drawer per register as a dimension. Sales stay with their orders.
  - Checks: a shift with mixed tenders, a refund in another shift and a wrong count ties to the drawer count; describing a closed shift again posts nothing new; tips corrected after the close post the difference; card tips paid through payroll clear tips payable.
- [ ] **10-P3-4 Subscription payments** (size M; needs 10-P3-1, 10-P2-10)
  - Build: a source for a sign-up paid at its own checkout, from its succeeded attempts; a durable payment record per renewal billed by the gateway (amount, tax, gateway id, period, mode) in Subscriptions, written with the renewal, and its source; revenue over the period.
  - Checks: a subscription sold through an order posts with the order only, one sold at its own checkout posts once; a sign-up paid later or on account belongs to its transaction; a webhook repeated or out of order gives one record; a refund of a renewal finds it.
- [ ] **10-P3-5 Processor settlements** (size L; needs 10-P0-3)
  - Build: `ProviderSettlement` (payout id, date, currency, amount, state) with items (kind, gross, fee, net, provider reference) and `IProviderSettlementSource` in Transactions; the Stripe provider over balance transactions listed by payout, with a daily catch-up; a list and a page of settlements. It is useful without the ledger.
  - Checks: recorded sandbox payloads: several charges, a refund, a fee, a lost and a won dispute, a transfer to a vendor, a failed payout, a currency conversion; the items add up to the payout; manual payouts, which the provider does not itemize, are listed as not explained. Journey: open a payout and see what it holds.
- [ ] **10-P3-6 Sales tax** (size M; needs 10-P3-1, 10-P3-4)
  - Build: `ITaxReturnObserver` source for filed returns and payments; an optional link from a return's payment to the check or disbursement that paid it (it has none today), which then posts it alone; the first `ITaxReturnDataProvider`, giving gross, exempt and taxable sales per jurisdiction from the same events, through a consumer in Taxation that keeps its own row per event and jurisdiction; tax payable reconciliation by jurisdiction.
  - Checks: boxes for a period equal the events behind them; an amended return posts only the difference; a payment removed from a return is reversed; a payment made by check posts once, and one with no link beside a check of the same amount is listed; a period that began before events were collected says so on the return; the provider works with Financial Events on and the ledger off.
- [ ] **10-P3-7 Commerce reconciliation reports** (size M; needs 10-P3-2, 10-P3-6, 10-P3-9)
  - Build: reports for gift cards, customer credit, customer deposits, refunds payable, disputed payments and clearing per provider, with the age of what is open.
  - Checks: planted differences per report. Journey: find a missing payout from the clearing report.
- [ ] **10-P3-8 Revenue on shipment** (size M; needs 10-P3-1)
  - Build: the setting per product type (on payment, on shipment), customer deposits until a shipment of Shipping leaves, part shipments, pickup, cancellation of what is not shipped. A service sold for a period uses 10-P2-10.
  - Checks: golden rows; three part shipments release exactly the order's revenue; an invoiced order follows the same setting through its invoice lines; a product that never ships is released on payment.
- [ ] **10-P3-9 Settlement posting and clearing** (size M; needs 10-P3-1, 10-P3-5, 10-P7-3)
  - Build: the source for fees, payouts and dispute money only; charges, refunds and vendor transfers of a settlement are matched to the payments, refunds and disbursements already posted, never posted again; clearing account reconciliation per provider with what is not in a payout yet.
  - Checks: golden rows; clearing returns to zero for a month whose payouts all arrived; a charge the site does not know is listed; a vendor paid through the processor leaves clearing once; a converted charge's rate difference goes to realized gain or loss and does not stay in clearing.

### Phase 4: payroll, banking, expenses and other sources

Goal: money out is in the books. Entry condition: Phase 2 exit check (Phase 3 is not needed, except where named). Exit check: a reference pay run leaves net pay owed at zero after payment and taxes payable equal to Payroll's liabilities.

- [ ] **10-P4-1 Payroll source** (size M; needs 10-P2-2, 10-P0-7)
  - Build: modified-time columns on the pay run and pay statement indexes; the choice of what a statement line is (wage, tax, deduction, contribution, reimbursement, no entry) taken out of `PayrollJournal` so the journal export and the new source share it; `PayRunFinancialEventSource`: one confidential event per run and employer grouped by role, code and department; voided statements; codes from `PayrollJournalSettings` and team ledger codes offered as starting rules, matched to ledger account numbers. The journal's output and export stay as they are.
  - Checks: `PayrollJournalTests` pass unchanged; totals equal the **Journal entries** data set for the same run in every payroll fixture; a zero line, an imputed income line and a memo line post nothing; a run paid in part, retried or reversed posts once; a ledger user without payroll permission sees account totals and no person.
- [ ] **10-P4-2 Payroll liabilities** (size M; needs 10-P4-1)
  - Build: tax deposits recorded in Payroll, with a new optional link to the check or disbursement that paid one (`TaxDeposit` has none today); a linked deposit posts through 10-P4-3 only; reconciliation with `ITaxLiabilityService` by agency and period. Works for the new taxes of project 01 without a change here, because it reads agencies and codes as facts.
  - Checks: deposits early, late and over; a country pack with its own agencies; a code the rules do not know becomes an exception; a deposit paid by check posts once, and one with no link beside a check of the same amount is listed.
- [ ] **10-P4-3 Checks and disbursements** (size M; needs 10-P2-2)
  - Build: sources over `Disbursement`, and over `CheckRecord` for a check that belongs to no disbursement; the payable each one settles from the kind of record it pays (pay statement, garnishment, vendor payout, tax deposit, supplier bill); the ledger account linked to its bank account; a ledger account field on **Write a check** through `ICheckWriteHandler`; void, stop, reissue, returned and failed.
  - Checks: a pay deposit, and a disbursement paid by check, are each posted once; a void in a later period reverses there; historical and spoiled checks post nothing; a transfer between own accounts posts once.
- [ ] **10-P4-4 Marketplace and fundraising** (size M; needs 10-P3-1, 10-P4-3)
  - Build: a modified time on earnings, payouts and donations; vendor earnings, principal or agent per vendor (the payout itself is a disbursement and posts through 10-P4-3); donations with campaign and restriction, release of a restriction by a journal template.
  - Checks: held earnings are a liability from the sale; a refund after payout leaves a vendor receivable; campaign totals equal `DonationService`; a vendor's product or a donation on an order that an invoice owns posts to the vendor or the campaign, not to revenue.
- [ ] **10-P4-5 Expenses** (size M; needs 10-P4-1, PR #1558 merged)
  - Build: approved expense report source; `GlCode` as the lookup value checked against the chart; company card payable; reimbursement through payroll clears the payable.
  - Checks: an expense reimbursed by payroll is an expense once; foreign currency on the expense date; an item rejected inside an approved report posts nothing.
- [ ] **10-P4-6 Several legal entities** (size M; needs 10-P4-1)
  - Build: more than one book per tenant, `IFinancialEntityBookResolver` by employer, store location or a rule, book picker on every ledger screen, per-book access.
  - Checks: an event reaches one book; a user of book A cannot read book B by any report, export or data set; documentation states that intercompany and consolidation are not handled.

### Phase 5: supplier bills and stock cost

Goal: expenses, payables and margin are complete. Entry condition: 10-P4-3 for paying and posting bills; for purchase order matching and stock, PR #1558 merged (it rewrites much of Inventory). Exit check: received goods, their bills and payments leave goods received not invoiced and payables equal to their lists.

- [ ] **10-P5-1 Payables block** (size L; needs 10-P0-4)
  - Build: the Payables projects; `SupplierBill` and `SupplierCredit` (supplier as a `PartyRef` to an account, supplier's number, dates, term from `IPaymentTermManager`, lines with a ledger account code, a purchase order line or an expense category, tax, attachments, status), manager, command service, observer, recipe and deployment steps. The bill holds a code; it does not reference the General Ledger module.
  - Checks: the same supplier number twice is refused with an override; an approved bill is immutable; totals with recoverable and not recoverable tax; the block works with the ledger off.
- [ ] **10-P5-2 Bill screens and approval** (size L; needs 10-P5-1)
  - Build: list, editor, approval type `SupplierBill`, supplier section on the account page.
  - Checks: preparer cannot approve; an approved bill has no edit route. Journey: enter a bill with an attachment and approve it as another user.
- [ ] **10-P5-3 Paying bills** (size M; needs 10-P5-2, 10-P4-3)
  - Build: payment run by due date and discount through `IDisbursementService` and `ICheckService`, partial payment, remittance on the check stub, credits applied.
  - Checks: a repeated run pays once; a returned payment reopens the bill; a supplier's bank account is paid only when Banking counts it as verified; the disbursement's kind of record is the bill, so it is posted once.
- [ ] **10-P5-4 Payables posting and aging** (size M; needs 10-P5-3, 10-P0-7, 10-P2-10)
  - Build: event source for bills, credits and discounts (the payment posts through 10-P4-3), control total as of a day, aged payables, reconciliation, prepaid expense by the service dates of a bill line (10-P2-10).
  - Checks: golden rows; aging as of a past date; early payment discount.
- [ ] **10-P5-5 Stock cost in Inventory** (size L; needs PR #1558 merged)
  - Build: `StockCostEntry` per movement (quantity, unit cost, currency, method, value after) with weighted average first and first-in first-out second, cost on receipt from the order line converted on the receipt date, revaluation on a later bill price, a cost start step for existing stock, a stock value report.
  - Checks: value never changes on a transfer; negative stock is costed at the last cost and corrected on receipt; a return uses its sale's cost; both methods equal a hand-worked table; concurrent sales keep value equal to quantity times cost.
- [ ] **10-P5-6 Inventory source** (size M; needs 10-P5-5, 10-P5-4, 10-P5-7, 10-P3-8)
  - Build: events for received, sold, returned, counted, adjusted and used stock; inventory and goods received not invoiced reconciliation, which is also the month-end accrual of goods not billed yet; margin by product.
  - Checks: golden rows; ledger inventory equals the stock value report after 10,000 random movements; a sale at payment and cost at shipment land by the site's timing rule.
- [ ] **10-P5-7 Match bills to purchase orders** (size M; needs 10-P5-2, PR #1558 merged)
  - Build: a bill line names a purchase order line; quantity received, billed and open; quantity and price tolerance; suggested lines from what is received and not billed; the bills on the purchase order's page through a display driver.
  - Checks: over-billing beyond tolerance needs a reason; two bills for one receipt never bill it twice; a return to the supplier lowers what can be billed. Journey: receive an order, enter the bill, match, approve.

### Phase 6: bank lines and reconciliation

Goal: reconcile a bank account to its statement. Entry condition: Phase 1, because entries made by hand can be matched too; the more sources are posted, the more lines match. Exit check: a month of the reference bank account reconciles to zero with every line explained.

- [ ] **10-P6-1 Bank Statements feature and CSV import** (size L; needs 06-P2-3 and 06-P2-7)
  - Build: the Banking records and services of 5.8, statement list, import page with a saved column mapping per account (date format, sign, separate debit and credit columns) through the column profiles of Content Transfer (shared work S8 in the [index](README.md): 06-P2-3 and 06-P2-7 describe them; if project 06 hasn't built them, build each first, as its own pull request), duplicate review.
  - Checks: A12 for CSV; European decimals; wrong sign warning from the closing balance; a file for another account is refused where the format names one. Journey: import a file and map its columns.
- [ ] **10-P6-2 OFX and CAMT.053** (size M; needs 10-P6-1)
  - Build: parsers for OFX 1.x (SGML) and 2.x (XML) with QFX, and camt.053 versions 02 and 08, with external entities disabled, size limits and streaming.
  - Checks: sample files published by the standard bodies and banks, kept in fixtures only where their terms allow it, otherwise listed by address and generated look-alikes used; opening plus lines equals closing; reversals and batch entries keep their sign.
- [ ] **10-P6-3 BAI2 and MT940** (size M; needs 10-P6-1)
  - Build: parsers with continuation records, implied decimals, control totals, transaction codes and the `:86:` structured text variants.
  - Checks: control total errors stop the import with the record number; as 10-P6-2 for samples.
- [ ] **10-P6-4 Plaid bank feed** (size M; needs 10-P6-1)
  - Build: `PlaidBankFeedProvider`: consent for transactions when linking or in update mode, item kept with its cursor, `SyncTransactionsAsync` until there is no more, restart on a change during paging, the sync webhook and a daily catch-up, sign inversion, removal and change of lines.
  - Checks: recorded pages: pending to posted, removed, modified, error during paging, revoked access; a line already matched that Plaid changes becomes an exception. The sandbox run is named in section 9.
- [ ] **10-P6-5 Matching** (size L; needs 10-P6-1, 10-P1-6)
  - Build: `BankMatchingService`, proposals with reasons, rules with conditions and proposed entries, automatic rules, undo.
  - Checks: a deposit that matches clearing or cash-in-transit items posts one move to the bank, and undoing the match reverses it; on a labelled set of 2,000 lines no automatic match is wrong, and the share matched is reported, not targeted; the many-to-one search stops at its limit; two people matching one line at once give one match.
- [ ] **10-P6-6 Bank deposits** (size M; needs 10-P2-5)
  - Build: `BankDeposit` in Banking that groups cash and checks from undeposited funds, a deposit slip through Business Documents, its event source.
  - Checks: an item is deposited once; a returned check leaves the deposit whole and posts a reversal against the bank, not undeposited funds; undeposited funds equals the items not deposited.
- [ ] **10-P6-7 Reconciliation** (size L; needs 10-P6-5)
  - Build: `BankReconciliation` record, work page with both sides and the live difference, complete, reopen with permission, report with outstanding items.
  - Checks: A11; the opening balance chain; completing twice; a later void of a cleared payment is flagged. Journey: reconcile a month with a fee, a deposit and an outstanding check.
- [ ] **10-P6-8 Clearing back to checks and disbursements** (size S; needs 10-P6-7)
  - Build: clear checks through `ICheckService.ClearAsync`, mark submitted disbursements settled through `IDisbursementService`, un-clear on reopen.
  - Checks: a stopped or voided check that clears is an alert, not a status change; the clear date is the bank's.

### Phase 7: close

Goal: close a month and a year with evidence. Entry condition: Phases 1, 2 and 6. Exit check: the reference company closes twelve months and a year.

- [ ] **10-P7-1 Recurring and reversing journals** (size M; needs 10-P1-6)
  - Build: templates with a `RecurrenceRule`, fixed or formula amounts from balances, drafts or automatic posting, automatic reversal on the first day of the next period.
  - Checks: a template run twice for a period posts once; month-end dates; a reversal waits for its period to open.
- [ ] **10-P7-2 Prepaid agreement revenue** (size M; needs 10-P2-10, 10-P2-9)
  - Build: the Invoicing source gives the lines `IPrepaidRevenueSource` names the deferred revenue role and no time schedule (10-P2-10); release by use from that source instead of by time. The source works a period out again from the agreement as it is now, so the ledger stores what it released per usage key and posts only the difference, as a numbered adjustment of the same key.
  - Checks: used plus expired plus left equals billed; asking again posts nothing; time entered late for a closed period posts the difference as a late event; a retainer with a service period is released once, by use; a line posted as revenue before this item releases nothing.
- [ ] **10-P7-3 Foreign currency** (size M; needs 10-P2-5)
  - Build: realized gain or loss at settlement, revaluation of monetary accounts at the period-end rate with automatic reversal, a report per currency.
  - Checks: the P0-1 foreign example; partial payments at three rates; revaluing twice posts the difference; non-monetary accounts are untouched.
- [ ] **10-P7-4 Close checklist** (size L; needs 10-P2-6, 10-P6-7, 10-P7-1)
  - Build: `PeriodCloseRun` with checks from `IPeriodCloseCheck` (exceptions zero, suspense zero, control totals agree, banks reconciled, drafts posted, revaluation and releases run, integrity verified) and manual tasks with owner and attachment, approval type `PeriodClose`, soft close, close, reopen with a reason, lock.
  - Checks: A10 and A13; reopening a month reopens later closed months or is refused, by setting; checks recorded with their figures. Journey: a close with one failing check, fixed and approved.
- [ ] **10-P7-5 Year end** (size M; needs 10-P7-4)
  - Build: closing entry to retained earnings (or net assets by restriction), carry forward, prior year adjustment that updates it, year lock.
  - Checks: revenue and expense start at zero; the year's profit and loss leaves out closing entries and is the same before and after, as is the balance sheet; a prior year entry updates retained earnings once.
- [ ] **10-P7-6 Cash flow statement** (size M; needs 10-P1-9)
  - Build: indirect method from cash flow classes, with a worksheet and unclassified accounts listed.
  - Checks: change in cash equals the bank and cash accounts for every period tested; non-cash entries (depreciation, revaluation) are adjusted.
- [ ] **10-P7-7 Cash-basis profit and loss** (size M; needs 10-P2-5, 10-P5-4; only if open question 3 is answered yes)
  - Build: a report that takes revenue and expense when settled, from the settlement links of receivables and payables, with its method printed.
  - Checks: the accountant's worked example; accrual less the change in open items equals cash basis.
- [ ] **10-P7-8 Close package** (size S; needs 10-P7-4, 10-P7-6)
  - Build: one download with statements, reconciliations, checklist, exceptions history, late postings, the last hash and the general ledger export.
  - Checks: figures equal the screens; the export permission is needed; the package of a locked period is the same when made again.

### Phase 8: scale and proof

Goal: evidence for the last criteria. Entry condition: the phases being proved. Exit check: A9, A14 and A16 recorded.

- [ ] **10-P8-1 Volume generator and benchmark** (size M; needs 10-P2-2; S1 for the databases)
  - Build: seeded generator of 1,000,000 entries in `tests/CrestApps.OrchardCore.Benchmarks`, timed queries of A14, posting rate, table sizes, run by hand or on a schedule, not on pull requests.
  - Checks: results stored with machine, database version and commit; the totals of the generated books are known before the run.
- [ ] **10-P8-2 Query and index tuning** (size M; needs 10-P8-1)
  - Build: only what the benchmark shows: index columns, keyset paging, query plans.
  - Checks: before and after figures in the pull request; no invariant test changes.
- [ ] **10-P8-3 Posting under failure** (size M; needs 10-P2-2)
  - Build: crash and race tests at each step of the posting flow and of the close, on two nodes; uses the S2 kit if it exists, otherwise a local fault hook.
  - Checks: at least 1,000 seeded runs end with A1, A4 and A10 true; a failing seed is kept as a test.
- [ ] **10-P8-4 Sealed companies** (size S; needs 10-P7-4; S3, S4)
  - Build: the adapter that loads a sealed company, runs its months and returns statements to the runner.
  - Checks: A9; the score lists areas, not answers.
- [ ] **10-P8-5 Parallel month with an accountant** (size S; needs 10-P7-4)
  - Build: import of the accountant's trial balance, a difference report, and corrections as new fixtures.
  - Checks: every difference has a cause and an owner; A16 signed.
- [ ] **10-P8-6 Setup guide and recipe** (size M; needs 10-P7-4)
  - Build: a **Set up accounting** wizard on Wizard (chart, start date, bank accounts, profile, preview, turn on), user manual chapters for bookkeepers, a development skill for writing an event source.
  - Checks: a person new to the product opens books on a sample store with the guide only. Journey: the whole wizard.

Totals: Phase 0 has 7 items, Phase 1 has 11, Phase 2 has 10, Phase 3 has 9, Phase 4 has 6, Phase 5 has 7, Phase 6 has 8, Phase 7 has 8 and Phase 8 has 6: 72 items (7 small, 48 medium, 17 large).

## 7. Tests

Every item with a screen also ships its Playwright journey at desktop and phone width, a UX checklist with screenshots, and its docs.

**Builders write**

- **Unit and property tests:** invariants A1 to A3 over generated entries, currencies with 0, 2 and 3 decimals, extreme amounts, rule matching, period calendars.
- **Source contract tests:** one class per source from the shared base (determinism, balance by role, claims, silence for facts another record owns, unique ids, no personal data, changed-since paging).
- **Golden postings:** the fixtures of 10-P0-5 to 10-P0-7, which builders may read and may not edit.
- **Integration tests:** new project `tests/CrestApps.OrchardCore.GeneralLedger.IntegrationTests` on `OrchardTestHost`: the one-sale matrix of A17 through the real Orders, Checkout, Invoicing and Transactions services, lost signals, two nodes, feature off and on, replay, backfill, posting against close, permissions per book and per source.
- **Independent replay:** hledger on every pull request that touches the ledger. It proves arithmetic, periods and statement grouping. It does not prove that a posting rule chose the right account, because it reads our entries.
- **Zero-change test (A15):** a tenant of the existing recipes before and after, compared by tables, jobs, menu and permissions.

**Builders do not see** (S4)

- At least three companies (a service firm, a store with stock and gift cards, an employer with payroll and foreign currency) given as source documents. Their expected journals, statements and control totals are prepared from the documents by someone who builds nothing here, checked by the accountant, and replayed in plain-text accounting.
- Planted defects in those companies: a duplicated webhook, a payment in a closed period, a wrong rate, an invoice made after its order was posted, a refund whose credit note came a month later, a changed bank line, two equal bank lines.
- Bank files whose correct matches are known only to the runner.
- Results come back as counts per area. A failing area is reproduced with new made-up data, never by revealing the sealed case.

## 8. Risks and the hardest part

**The hardest part is one correct entry per economic event**, not the ledger's arithmetic. An order, invoice, transaction, attempt, payout and bank line can all be the same money. The ownership table and claims (section 5.3), the settling delay, supersession and control totals exist for this, and A17 is its test. 10-P0-3, 10-P2-5, 10-P3-1 and 10-P3-9 deserve the most careful review. The next hardest is a balance as of a past day from owners that mostly keep the balance of now.

| Risk | Answer |
| --- | --- |
| A default posting is wrong and many sites use it | Unsigned rows are labelled in the product, preview is the default, profiles are versioned, repost works in open periods |
| A source changes its record in a way that changes past events | Drift detection, contract tests that run with the owner's own tests, a review rule for the owners' records |
| The books become a second place to change receivables | Control accounts refuse manual lines by default; the owner is changed, never the ledger |
| One worker per book is too slow | Batches under one lock, measured in 10-P8-1; the fallback is one entry per day and account for high-volume kinds, with drill-down through the event list |
| Payroll detail must stay private in the ledger | Confidential events are grouped, and drill-down needs Payroll's permission; tested in 10-P4-1 |
| Bank formats differ per bank | Closing balance and control totals must agree or the import stops; column mapping per account; new variants are fixtures |
| The plan is large | Each phase ships alone; Phases 1 and 6 give hand-kept books that reconcile to the bank, and Phase 2 shows whether automatic posting is wanted before the rest is started (open question 1) |
| A new module describes a sale another record already posted | Its amounts carry a claim, so it is stopped in the store as `DoubleClaim`, and the source contract tests ask for the claim |
| PR #1558 merges late or changes | Only 10-P2-9, 10-P4-5, 10-P5-5, 10-P5-6, 10-P5-7 and 10-P7-2 wait for it |

## 9. What needs a person

| Who | What | Blocks | What continues without it |
| --- | --- | --- | --- |
| A licensed accountant (in the United States, a CPA; other countries need their own) | Sign the policy sheet and posting tables; review the starter charts; prepare or check sealed answers; run the parallel month | Approved default profiles, A9 and A16 | All code, with defaults marked unsigned |
| The maintainer | The open questions of section 11, and naming the accountant | Phase 3 onward for questions 1 to 3 | Phases 0 to 2 |
| Someone who builds nothing here | Golden postings (10-P0-5 to 10-P0-7) and sealed companies | Source items, A9 | Phase 1 |
| Plaid account owner | A sandbox item with transactions, later production approval for that product | The live check of 10-P6-4 | Recorded payloads |
| Stripe account owner | A test account with payouts, fees and a dispute | The live check of 10-P3-5 | Recorded payloads |
| A business willing to share one closed month, made anonymous | Trial balance, bank statement and documents; kept in the private place of S4, never here | 10-P8-5 | Everything else |
| Bank or format owner | Terms of use for sample files and specifications (OFX, BAI2, now under X9, MT940) | Shipping real samples in this public repository | Generated look-alikes |

## 10. Dependencies and shared work

- **Owns S6.** Other projects add to it as follows: 01 needs no new event type (new taxes are codes and agencies on the payroll source, which reads statement lines through the same rule as the Payroll Journal data set, so what 01 tests on that data set holds for the ledger); 05 sells through Orders and Invoicing, so course sales need only a product fact, and any new way to take money outside them needs a row in the ownership table; 06 reads nothing from the ledger or the feed and creates no postings: its corrections arrive as ordinary billable items, invoices and credit notes; 09 uses the invariants A1, A4 and A6 as checks after its simulated failures; 04 may prepare drafts and read statements under the caller's permissions.
- **S1** (project 02) for PostgreSQL and SQL Server. The current test host covers SQLite and SQL Server. **S2** for 10-P8-3, not required. **S3** (project 04) for the reference company; this plan lists the figures it must include: opening trial balance, one foreign customer, one payout with fees, one pay run, one purchase order received and part billed, one annual prepaid service. **S4** (project 02) for sealed companies.
- **Existing plans:** changes "out of scope" of the [invoicing plan](../invoicing/invoicing-plan.md) and the [payroll plan](../payroll/payroll-plan.md) from "never" to "in the optional General Ledger". Their exports stay.
- **Order between phases:** 0 and 1, then 2 and 6 in any order, then 3 and 4 in any order, paying bills after 10-P4-3, 7 after 2 and 6, 8 along the way; 10-P7-3 comes before 10-P3-9. 10-P3-5 and 10-P5-1 are useful without the ledger and can start early. Phase 1 and Phase 2's source items can be built side by side once 10-P0-2 is merged.
- **Pull request #1558** as listed in section 8; **#1706** decides only the form of background work; **#1319** changes Transactions contracts (payment attempt, issue kinds, renewals) that 10-P2-5, 10-P3-4 and 10-P3-5 build beside, so merge it first.

## 11. Open questions

| # | Decision needed | Recommendation | If nobody answers |
| --- | --- | --- | --- |
| 1 | How far to build before asking users? No issue in the public repository asks for a general ledger (searched 2026-12-28; the only match for "accounting" is a proposal about fiscal fields on invoices). | Build Phases 0 to 2, then Phase 6 for books that reconcile, announce them as a preview, and decide on the rest with what users report | Work stops for a decision after Phase 2 |
| 2 | Revenue on shipment or on payment for physical goods | Both are built; default by the accountant's answer, on shipment where Shipping is on | On payment, with a note in setup |
| 3 | Is a cash-basis report needed | Ask the accountant; many small firms file on the cash basis | 10-P7-7 is not built |
| 4 | Supplier bills in this project (D9)? PR #1558 says payables stay outside | Yes, small, as its own block that works without the ledger | Phase 5 is built as planned |
| 5 | Average or first-in first-out cost as default | Weighted average | Weighted average |
| 6 | Several legal entities in the first release | Keep the key from the start, build the screens in 10-P4-6 | As recommended |
| 7 | Which country's chart ships first | United States, services and retail; other charts as recipes by contributors | As recommended |
| 8 | Bad debts: direct write-off or allowance | Accountant decides per site; direct write-off as the simple default | Direct write-off, marked unsigned |
| 9 | Deferral schedules move revenue recognition into the site, which PR #1558's D-09 left outside. How far should they go | By time from the service dates and by use of a prepaid agreement, nothing more; a site on Accounting Sync keeps D-09 | As recommended |

## 12. Assumptions and what was not verified

- **Nothing was built or run.** Statements about code come from reading `main` at 159a3d2b and the pull request heads named at the top.
- **Accounting rules are not cited to paragraphs here.** Revenue timing, principal or agent, breakage, donor restrictions, allowance for bad debts and foreign currency follow the accountant's reading of the current standards (for US GAAP, topics 606, 958, 326, 330 and 830 of the FASB codification; to confirm against the codification).
- **Gift card expiry and unclaimed property** depend on state and national law, which this plan does not state. Breakage is off by default.
- **Formats.** Search results confirm that OFX Banking 2.3 is offered by the [Financial Data Exchange](https://financialdataexchange.org/about-fdx/ofx-work-group/), that BAI2 has a successor in ANSI X9.121, and that camt.053 carries opening (`OPBD`) and closing (`CLBD`) booked balances, a credit or debit indicator and a reversal indicator. The specifications were not opened. MT940 rules are to confirm against SWIFT's documentation.
- **Plaid.** Its [transactions documentation](https://plaid.com/docs/api/products/transactions/) describes the cursor, added, modified and removed lists, and restarting after a change during paging. The sign (positive when money leaves) is taken from the comment on `PlaidTransaction.Amount` in this repository, to confirm against the API reference.
- **Stripe.** Its [payout reconciliation documentation](https://docs.stripe.com/reports/payout-reconciliation) says balance transactions can be listed by payout for automatic payouts. Whether every fee kind can be itemized is to confirm in 10-P3-5.
- **hledger** documents a strict check and separate checks, [manual](https://hledger.org/manual). Its licence and the release file to pin are to confirm before 10-P1-10; Beancount is the alternative.
- **Performance figures in A14 are targets**, chosen for a business with about 1,000,000 entries; no measurement exists. One worker per book posts them, so the rate is the first thing 10-P8-1 measures.
- **The settling delay of 10 minutes is a guess.** The time between saving an order, its transaction and its invoice was not measured. 10-P3-1 measures it; the claims and supersession keep the books right whatever it is.
- **Balances as of a past day** are assumed to follow from each owner's dated history. This was checked by reading for transactions, stock movements and balance activity only.
- **Order, payroll and bank fixtures** of the reference company depend on S3, which does not exist yet.
