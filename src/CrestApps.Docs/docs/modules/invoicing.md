---
sidebar_label: Invoicing
sidebar_position: 17
title: Invoicing
description: Invoices and credit notes posted to the Transactions ledger, with line items, tax, payment terms, numbering and printable business documents.
user_manual:
  - user-manual/commerce/invoicing
---

| Feature | Feature ID | What it adds |
| --- | --- | --- |
| **Invoicing** | `CrestApps.OrchardCore.Invoicing` | Invoices and credit notes, their stores and indexes, the invoice commands, the permissions and the invoicing settings. Depends on Transactions, Payment Terms, Business Documents and Business Documents PDF (every issued invoice is archived as a PDF, and sent and downloaded as one). |
| **Invoicing Estimates** | `CrestApps.OrchardCore.Invoicing.Estimates` | Estimates (quotes): drafted, sent with a number, accepted or declined by the customer online, revised, expired, and turned into a draft invoice or a deposit invoice. Depends on Invoicing. |
| **Invoicing API** | `CrestApps.OrchardCore.Invoicing.Api` | Invoices over the commerce JSON API: staff list, draft, issue, send and void them, record payments and download PDFs; customers read their own. Depends on Invoicing. |
| **Invoicing Billing** | `CrestApps.OrchardCore.Invoicing.Billing` | Bill work and costs: charges kept to bill later (expenses with a markup, fees) and, with Time Tracker, tracked time at an hourly rate, put on draft invoices and let go if the invoice is voided. Depends on Invoicing. |
| **Invoicing Collections** | `CrestApps.OrchardCore.Invoicing.Collections` | Late-fee policies that charge overdue invoices with debit notes linked to them; customers' open-item and activity statements as a page, a PDF and an e-mail. Depends on Invoicing. |
| **Invoicing Recurring** | `CrestApps.OrchardCore.Invoicing.Recurring` | Recurring plans that make an invoice on a schedule (a draft, issued, issued and sent, or issued and charged), with the period written into their lines, catch-up within a limit, pause and resume, price rises, and an end by date or number of runs. Depends on Invoicing. |

Invoicing owns the documents: an invoice is drafted with lines, issued with a number, and posted to [Transactions](transactions) as what the customer owes. Everything about the money (payments, refunds, adjustments, reminders, pay links) stays in the ledger; the invoice mirrors what the ledger says. Prices, discounts and tax are worked out by one calculator (EN 16931 arithmetic) shared with credit notes, estimates and recurring plans.

<YouTube video="invoicing-invoices" title="Video overview of invoicing: finding, creating and issuing invoices, splitting them into payments and what issuing does" />

## Projects

- **`CrestApps.OrchardCore.Invoicing.Abstractions`** holds the model (`Invoice` and `CreditNote` on the shared `InvoicingDocument` header, `DocumentLine`, `DocumentCharge`, `DocumentTax`, `DocumentTotals`, `DocumentParty`, `DocumentIssuer`, `DocumentEvent`), `InvoicingSettings`, the calculator contract (`IDocumentCalculator`, `IDocumentTaxProvider`), `IInvoiceManager` with `InvoiceQuery`, `IInvoiceCommandService` with `InvoiceCommandResult`, `IInvoiceObserver` and `InvoicingConstants`.
- **`CrestApps.OrchardCore.Invoicing.Core`** holds `DocumentCalculator`, the life cycle rules (`InvoiceLifecycle`, `CreditNoteLifecycle`, `CreditNoteRules`), the stores (`IInvoiceStore`, `ICreditNoteStore`) and their indexes (`InvoiceIndex`, `CreditNoteIndex`), `InvoiceManager`, `InvoiceHandler`, `InvoiceIssueRules`, `DefaultInvoiceCommandService`, `InvoicingPermissions` and `AddInvoicingCore()`.

## Records and indexes

Invoices and credit notes are catalog records in the `Invoicing` collection (`InvoicingConstants.CollectionName`, declared in `StoreCollectionOptions` by the feature's startup so its document table is created), saved with concurrency checks. `InvoiceIndex` holds the number, status, settlement, bill-to (kind, id, name), reference and purchase order number, currency, total, amount due, due date, issue time, created time, transaction id and source; `CreditNoteIndex` the number, invoice id, status, currency, total and issue time. `IInvoiceManager.PageAsync(page, pageSize, InvoiceQuery)` filters by status, settlement, bill-to parties, overdue date, source and a search over number, bill-to name and reference, newest first. `FindByTransactionIdAsync` and `FindByNumberAsync` find one.

Drafts are created and changed through `IInvoiceManager` (a `CatalogManager<Invoice>`). `InvoiceHandler` audits them and refuses lines out of range: a quantity of zero or less, a discount given both as a percentage and an amount, a percentage outside 0 to 100, an amount below zero or above the line, and negative charges. It refuses any change to an invoice that is no longer a draft: after issue only the commands change it.

`InvoiceCalculation` (Invoicing.Core) builds the calculator's context from an invoice and the settings (`CreateContext`) and stores the tax breakdown and totals on it (`ApplyAsync`). Issue and the draft editor both use it, so a saved draft shows the totals it will be issued with.

## Commands

`IInvoiceCommandService` changes an invoice after it is drafted. Each command takes the distributed lock `Invoicing:Invoice:{id}`, loads the invoice and its transaction fresh, decides from what the ledger holds (never from the amounts mirrored on the invoice), and is idempotent: repeating a completed command returns the invoice with `AlreadyDone`. Refusals come back in `Errors`. The service checks no permission; the caller does.

| Command | What it does |
| --- | --- |
| `IssueAsync(id)` | Fills what the draft leaves empty from the bill-to's [billing profile](parties) (contact, shipping address, tax id, exemption, copies, currency, culture, payment term), then a user's name and e-mail from the user store when no profile knows them (`ICustomerContactResolver`, so it works without the CrestApps Users module), then the party's name (`IPartyDirectory`), then the settings. It validates (someone to bill, a currency, at least one line, valid lines), checks the issue date (the one chosen on the draft, else today in the site's time zone; never after today unless `InvoicingSettings.AllowFutureIssueDate`, and with `ChronologicalIssueDates` never before the date of the last invoice issued, found by `IInvoiceStore.FindLastIssuedAsync`), calculates a final time for that date, sets the due date from the payment term and that date (`IPaymentTermCalculator`; a date typed on the draft wins; with neither it is due on issue), copies the issuer from the store profile and the default notes, terms and footer, takes the number (`IFinancialDocumentNumberGenerator`, kind `Invoice`), posts the transaction and opens the invoice, in one unit of work: a refused or failed issue takes no number and posts nothing. A command that fails, or throws, after taking a number cancels the session (`ISession.CancelAsync`), so a request that ends by saving its session doesn't keep the number: the next issue gets it. A zero total posts nothing and is paid at once. The invoice keeps a SHA-256 of what it says (`ContentHash`). |
| `VoidAsync(id, reason)` | Refused when an issued credit note credits the invoice. Otherwise cancels the transaction through `ITransactionCommandService.CancelUnpaidAsync`, which refuses under the transaction's lock when anything was paid, so a payment recorded a moment earlier is never canceled. Keeps the number. |
| `WriteOffAsync(id, reason)` | Writes off what the transaction still owes with a `WriteOff` adjustment naming the invoice; the adjustment refuses more than is owed under the transaction's lock. The invoice becomes `Uncollectible`. |
| `ReinstateAsync(id, reason)` | Takes back the write-off adjustment, so what it wrote off is owed again, and reopens the invoice. |

**The transaction an invoice posts** has `ReferenceType` `Invoice` and `ReferenceId` the invoice id, source `Invoicing`, the invoice number, the bill-to as payer (`SetPayer`) and its contact as `PayerContact`, the amounts and the tax lines (the rate as a fraction, as Taxation keeps it), the exchange rate, part payments when the invoice allows them, and is due at the end of the due date in the site's time zone. A user bill-to owns it; anyone else is a guest owner (the invoice id) reached at the bill-to's e-mail. An issue that finds a transaction already posted for the invoice reuses it.

After a command is saved, every `IInvoiceObserver` hears of it (`IssuedAsync`, `VoidedAsync`, `WrittenOffAsync`, `ReinstatedAsync`; each has a default that does nothing). An observer that throws is logged and does not undo the command.

## Admin pages

**Commerce** → **Invoices** (`InvoicesAdminController`, routes `Admin/invoices/{action}/{itemId?}`, named `Invoices{action}`) lists invoices through the `AdminList` shape (list name `Invoices`), in the List or Grid layout: number (or *Draft invoice*), status and payment badges, who it is billed to, the total and what is still due, and the due date, with search and the **Status** and **Payment** filters in the toolbar. **View invoices** opens it.

The draft editor (**New invoice**, **Edit draft**; **Create invoices and change drafts**) posts a plain form, mapped by `InvoiceDraftEditor`: each row keeps its line id (and what the editor does not show, such as a line's source or manual taxes) and the order it was posted in, a row removed in the browser is not posted and goes, and a row added and left blank is dropped. The editor draws no blank row: a document without lines shows **No lines yet** until **Add Line** adds one. The line items are the shared `_DocumentLinesEditor` partial (invoices, estimates, recurring plans and, read-only but for amounts, credit notes; model `DocumentLinesEditorViewModel`) with the `invoicing-document-lines` script and style: **Add line**, a remove button and up and down arrows per row, re-indexing the `Lines[n]` names; columns Kind, Description (details collapsible), Quantity, Unit, Price, Discount %, Tax category (Taxation's categories, `DocumentLinesEditorContext`) and Amount; each row's amount and the totals worked out as you type, for display only, the tax estimated from each line's last saved effective rate (`InvoiceLineEditViewModel.TaxRate`); the server's calculator stays the source of truth on save. With Products on, a row's product button searches `CrestApps.Products.ProductSearch` and fills the name, price, SKU, product id and tax category from `CrestApps.Products.ProductLine` (`Admin/api/crestapps/products/{id}/line`, **Edit content**); Invoicing finds both by route name and uses none of Products' types. The numbers are invariant `type=number` inputs, so a decimal-comma culture is safe; below 52rem of editor width each line is a stacked card. **Update** saves and stays, **Save draft** saves and opens the invoice, **Save and issue** saves and runs `IssueAsync` (also needs **Issue invoices**). The bill-to is one `ItemSelector` over `Admin/api/crestapps/invoicing/parties/search` (route `CrestApps.Invoicing.PartySearch`, **Create invoices and change drafts**), which searches every party kind of `IPartyDirectory` but guests and posts the party as `Kind:Id` (`PartyRef.ToString()`); the feature depends on Resources for the selector. An issued invoice never opens in the editor.

The invoice's page is built by the display drivers of `Invoice` for `InvoicingConstants.DisplayTypes.DetailAdmin` (`Content` is the main column, `Actions` the side), so another module adds a card with a driver of its own. `InvoiceDisplayDriver` adds the summary (bill-to, dates, purchase order, reference, total, paid, credited, still due, void reason, a link to the transaction for **Manage transactions**), the lines with the tax breakdown and totals, the history (times in the site's time zone), and the actions each viewer may take: **Edit draft**, **Issue** and **Delete draft** on a draft; **Write off**, **Reinstate** and **Void** on an issued invoice, each with its reason. The same driver builds the list rows (`SummaryAdmin` and `SummaryAdminGrid`).

`InvoiceCheckoutReferenceDescriber` names the invoice a transaction was posted for (*Invoice INV-1001*, linked to its page) wherever a transaction shows its reference.

## Approvals and revisions

**Approvals.** With **Approve invoices from** set (`InvoicingSettings.ApprovalThreshold`: 0 for every invoice, empty for none), a standard invoice whose total is at or above it, in its own currency (`InvoiceApprovalRules`), is not issued by `IssueAsync`: the result has `NeedsApproval` and the draft stays. `SubmitForApprovalAsync(id, submittedBy)` checks it as an issue would and moves it to `PendingApproval` (locked like an issued invoice, with no number and owing nothing); `ApproveAsync(id, approvedBy)` issues it, refused for whoever submitted it, and records `Invoice.Approval` (submitted, approved or rejected, by whom and when) and the history; `RejectAsync(id, rejectedBy, reason)` makes it a draft again with the reason. The permission **Approve invoices** (security critical, implies View invoices) approves and rejects. A recurring plan whose run needs approval submits the invoice and records it on the run. Debit notes and deposit invoices the site makes are not held for approval. On the invoice's page: **Submit for Approval** replaces **Issue** on such a draft; **Waiting for approval** offers **Approve and Issue** and **Reject** with a reason; the page title says **Invoice awaiting approval**; a rejection's reason shows on the draft.

**Revisions.** `ReviseAsync(id)` drafts a copy of an open standard invoice (`RevisionOfId`) with nothing paid on its debt, no credit note, no billed work and no taken-over order or renewal debt; the original is unchanged. Issuing the revision checks the original can still be replaced and, in the same command, cancels its unpaid debt on the ledger, voids it (*Replaced by INV-…*) and sets its `ReplacedById`; the observers hear the revision issued and the original voided. A second revision of the same invoice is refused once one was issued. The invoice's page has **Draft a Revision** (Create invoices and change drafts, and Issue invoices), which opens the copy in the editor, and links **Revises** and **Replaced by**.

## Payments and credit notes

<YouTube video="invoicing-credit-notes-and-corrections" title="Video overview of credit notes, voids, write-offs and revisions" />

**An issued invoice follows its transaction.** `InvoiceLedgerMirror` (Invoicing.Core) copies onto the invoice what its transaction holds: `AmountPaid` (paid less refunded), `AmountCredited` (the totals of the issued credit notes), `AmountDue` (what the transaction still owes; none once void or canceled) and `Settlement` (`Paid` when what was paid and credited covers the total, `PartiallyPaid` when anything was, else `Unpaid`; a write-off is never counted as paid). It adds a history entry per payment, payment taken back and refund, keyed by the ledger entry's id (`InvoicingConstants.TransactionEventReferenceType`), so each is added once. `InvoiceLedgerSync` runs it under the invoice's lock, once the ledger's change is saved, and only queues the invoice's update: it never saves the session itself, which may carry the ledger command's own work. `InvoiceTransactionHandler` (an `ITransactionPaymentHandler` and `ITransactionEventHandler`, registered by `AddInvoicingCore()`) mirrors at once after a payment is recorded or taken back, which the ledger reports after its save. A status change, a cancel and a refund are reported while the ledger command still has the transaction open, so they are handed to `IInvoiceLedgerSyncScheduler`: `DeferredInvoiceLedgerSyncScheduler` runs them as `DeferredWork` after the request, in a scope of its own that saves only the invoices it changed. A request whose invoice command holds the invoice's lock (`InvoiceCommandLocks`, set by the invoice and credit note commands) skips the mirror without waiting: the command mirrors what it changes itself. Anything missed is caught up when the invoice's page opens. Payments are recorded, and customer credit applied, on the transaction's page; the invoice links to it.

**Credit notes** (`ICreditNoteCommandService`, `DefaultCreditNoteCommandService`, under the invoice's lock):

| Command | What it does |
| --- | --- |
| `CreateDraftAsync(invoiceId)` | Drafts a credit note for an issued invoice that is not void, with a line for each invoice line still creditable (`CreditNoteRules.GetCreditable`): a line credited in full is copied as it is, one partly credited already is credited by what is left as one amount. The line keeps `CreditedLineId`. The disposition starts as `ReduceBalance` while something is owed, else `CustomerCredit` when the payer can hold credit, else `Refund`. One draft at a time: a second request returns the first with `AlreadyDone`. |
| `IssueAsync(creditNoteId)` | Calculates the credit note (`InvoiceCalculation`), checks its lines and `CreditNoteRules.Validate` (never more than is creditable per line and on the invoice), then checks the disposition before anything is numbered: `ReduceBalance` needs what the transaction still owes to cover the total, `Refund` what was paid and not refunded, `CustomerCredit` a payer who can hold credit (`ICustomerCreditService.CanHold`). It then takes the number (`FinancialDocumentKind.CreditNote`) and moves the money: a `Credit` adjustment naming the credit note (`DocumentKind` `CreditNote`, its id and number), `ITransactionCommandService.RefundAsync`, or `ICustomerCreditService.AddAsync` with the reference `CreditNote:{id}`, so a retry never moves it twice. A refusal from the ledger or the credit service cancels the session, so no number is used up. The credit note is then `Issued`, and the invoice gets a `credited` history entry and its mirrored amounts. |

Draft credit notes are edited (`CreditNotesAdminController`, routes `Admin/credit-notes/{action}/{itemId?}`, permission **Issue credit notes**): the reason, how the credit is given, notes, and each line's quantity, price and discount, or leaving a line out; a credit note adds no line of its own. **Save and issue** issues it. An issued credit note is never deleted. The invoice's page lists its credit notes and offers **New Credit Note** while something is creditable.

## Delivery

<YouTube video="invoicing-sending-and-payments" title="Video overview of sending an invoice, printing it, sharing it and taking payments on it" />

- **The document.** `IInvoiceDocumentBuilder` (`InvoiceDocumentBuilder`, Invoicing.Core) turns an invoice or credit note into a `BusinessDocument` of the kind `Invoice` or `CreditNote` (`InvoicingConstants.BusinessDocumentKinds`, registered as *Invoices* and *Credit notes*, so each has its own document template): the issuer and bill-to as the document keeps them (addresses through `IAddressFormatter` when the Addresses feature is on), the date, due date with the term, purchase order and reference (a credit note names its invoice), a row per line (sections and text lines as such, the discount under the line), the tax breakdown (rates in percent) and totals, and for an issued invoice what was paid, credited and is due. A draft carries a *Draft* watermark and a void one *Void*. Every `IInvoiceDocumentContributor` adds to it, then the template of its kind (or the one the document names) is applied.
- **The PDF.** `IInvoicePdfService` renders it with `IBusinessDocumentPdfRenderer`. When an invoice is issued, `InvoiceArchiveObserver` (an `IInvoiceObserver`) stores its PDF in `InvoiceArchiveFileStore`, a private tenant file store under `App_Data/Sites/{tenant}/InvoiceArchives` (`AddTenantFileStore`), and records the path in `ArchiveFile`; issuing a credit note does the same. Downloads and e-mails use the archived PDF from then on, so they are what was issued whatever the template becomes; a document without one is rendered from what it keeps. A PDF is never replaced.
- **Sending.** `IInvoiceSender` (`DefaultInvoiceSender`) sends the commerce e-mail kind `invoice-issued` to the bill-to's e-mail (or the address given), copying the bill-to's copy addresses unless others are given, with the PDF attached, `{{ Document }}` as its model and the values `Number`, `Total`, `AmountDue`, `DueDate`, `PayUrl` (the transaction's pay link while something is owed), `ViewUrl` (the share link), `CustomerName` and `StoreName`. A draft is issued first when **Sending a draft issues it** is on, and refused otherwise; a void invoice is never sent. The invoice records `SentUtc`, the delivery status `Sent` and a history entry naming the recipients.
- **Share link and viewed tracking.** `IInvoiceShareLinkService` signs the invoice id with `SignedTokenService` for the days the settings say (**Share links last (days)**). The link opens `invoices/view/{token}` (route `InvoicingView`, the `Invoice` controller, no sign-in), which shows the issued invoice in the site's theme with **Pay this invoice** (the pay link), **Download PDF** (`invoices/view/{token}/pdf`) and **Print**; an expired or altered link shows that it no longer works, and a draft is never shown. The first open by someone without **View invoices** sets `ViewedUtc`, the delivery status `Viewed` and a history entry (`InvoiceViewTracker`).
- **Admin.** The invoice's page has **Send and share**: **Send** (the send dialog: to, copy, blind copy; needs **Issue invoices** too for a draft), **Print** (`Admin/invoices/Document/{id}`), **PDF** (`Admin/invoices/Pdf/{id}`) and the share link with **Copy**. A credit note's page has **Print** and **PDF**.

## Customer pages and the account page

- **Who sees an invoice.** `IInvoiceVisibilityService` (`DefaultInvoiceVisibilityService`) lets a signed-in user see the issued invoices billed to a party they have billing access to (`IPartyMembershipService` with `PartyAccess.Billing`): themselves, their customer record, or an account they are an admin of; a plain member of an account doesn't see its invoices, and a draft is never shown. `CreateQueryAsync` returns an `InvoiceQuery` with `IssuedOnly` and `OnlyBillTo`, so a user with no party sees nothing rather than every invoice.
- **My invoices** (`my-invoices`, route `InvoicingMyInvoices`, permission **View own invoices**, in the customer's account menu and the `CommerceAccountPage` layout): the account menu's **Invoices** item (`InvoicesAccountMenu`) takes the place of the ledger's **Balances and invoices** (`account-transactions`), whose invoices are these, and the page's **Balance and Receipts** button opens the ledger's statement (`my-transactions`). It lists the customer's invoices, newest first, 25 a page, with the date, due date, total, what is still due, status and PDF; each opens on `my-invoices/{id}` with **Pay this invoice**, **Download PDF** and **Print**. Ticking several and **Pay selected** starts one checkout over their transactions (`StartCheckoutRequest.References`); one invoice starts the single checkout. Only invoices the customer may see and that are still owed are paid. Paying several needs them owed by the same payer and in one currency: the ledger now groups several transactions by the payer they name (an account's invoices placed by different buyers pay together) and by the owner otherwise.
- **The account page.** With Accounts enabled, Invoicing's `AccountsStartup` registers the account page's **Invoices** section (`AccountPageTabs.Invoices`) and `AccountInvoicesDisplayDriver` fills it: what the account owes and is overdue on per currency (from its open invoices, up to 500), its 20 newest invoices, and **New invoice**, which opens the editor billed to the account (`Admin/invoices/Create?billTo=Account:{id}`). Accounts no longer registers the section, and Accounts B2B no longer lists its terms transactions there.

## Work orders

With Work Orders enabled, Invoicing's `WorkOrdersStartup` registers `InvoicingWorkOrderBilling` (`IWorkOrderBilling`, `Priority` 10, so it bills instead of the plain debt Transactions posts). It turns the `WorkOrderBillingRequest` into an invoice: parts as `Item` lines (with the product), labor and other lines as `Service` lines, each with the line's or the request's tax category; billed to the request's payer with the work order's contact; `SourceType` `WorkOrder`, `SourceId` the work order and `Reference` its number; the request's payment term. It issues the invoice at once, which posts what is owed; an invoice that can't be issued stays a draft for someone to finish. Billing a work order again returns its invoice.

## Deposits and installments

A deposit is invoiced before the work as a deposit invoice (`Kind` `Prepayment`, titled **Deposit invoice** on its pages and PDF). `IInvoicePrepaymentService` (`DefaultInvoicePrepaymentService`, Invoicing.Core):

- `RequestDepositAsync(invoiceId, percent, amount)` drafts a deposit invoice for a percent or an amount of a draft invoice's total (worked out by the calculator first), billed to the same customer, with `RelatedInvoiceId` the draft and one `Deposit` line out of scope of tax (the final invoice carries the tax).
- `ListDeductibleAsync(invoiceId)` lists the deposit invoices a draft can deduct: issued, paid at least in part, in its currency, asked from it or billed to the same party, and not deducted by another invoice that is not void.
- `DeductAsync(invoiceId, prepaymentInvoiceId)` adds a `Deposit` line of a negative price, what was paid (at most the draft's total), with `SourceType` `Prepayment` and `SourceId` the deposit invoice (`InvoicePrepayments.AddDeduction`), so it is deducted once.

Converting an estimate in full deducts what was paid on its own deposit invoices (B1's `Deposit` conversion) the same way. A draft invoice's page has a **Deposits** card (`InvoiceDepositsDisplayDriver`, `InvoiceDepositsController`, **Create invoices and change drafts**) to **Ask for a deposit first** and to **Deduct from this invoice** each paid deposit; a deposit invoice's page links to the invoice it is for. The invoice editor offers the **Deposit** line kind, so a deduction keeps it when the draft is saved again.

Installments use the ledger's installment plans. With the [Installment Plans](installment-plans) feature, adding `Invoicing` (the invoices' `Transaction.Source`) to **Offer for balances from** (`InstallmentPlanSettings.CheckoutSources`) lets a customer paying an invoice choose to pay it in installments.

**A payment schedule set by staff.** An invoice's `Schedule` (`InvoiceInstallment`: due date, and an amount or a percent) is set in the editor's **Payment schedule** card (with Installment Plans on; standard invoices; the `invoicing-payment-schedule` script): amounts or percents chosen once for the whole schedule, **Add payment** and a remove button per part, and what is allocated and left to allocate shown as you type (following the line editor's live total); the server rules below are unchanged. `InvoiceSchedule.Resolve` checks it at issue (all parts by amount adding up to the total, or all by percent adding up to 100, the last part taking what rounding leaves; due from the issue date on, each after the one before) and a schedule that does not fit refuses the issue; the invoice is due in full on its last part's date. Once issued, `InvoiceScheduleStarter` (an `IInvoiceObserver`) calls `IInstallmentPlanService.CreateScheduleAsync`: the plan starts at once, each part is a ledger transaction of its own (`InstallmentPlan` reference, the invoice as `ParentReferenceType`/`ParentReferenceId`, the invoice's owner, guest contact and payer copied), outstanding from now and due on its date (so it can be paid early and gets the upcoming and overdue reminders), or pending and charged to the customer's default saved card on its date when the invoice is charged automatically; the invoice's own debt is canceled as replaced. The invoice keeps `InstallmentPlanId` and each part's `TransactionId`, `Number` and `IssuedAmount`; `InvoiceLedgerSync` mirrors the parts as one (paid, adjusted, refunded and still due summed; their timelines), so the invoice is partly paid and paid as its parts are, and `InvoiceTransactionLink` finds the invoice from any part. The invoice's page has a **Payment schedule** card (each part's due date, amount and status, linked to its transaction), and the printed document and PDF a **Payment schedule** section. Voiding a scheduled invoice with nothing paid cancels its plan; a credit note, a write-off or a revision is refused while it is split. If the schedule can't be set at issue (Installment Plans off, or a card schedule without a card), the invoice keeps its single debt and its history says why.

## Charging a saved card

An invoice with `AutoCharge` (the editor's **Charge the customer's saved card**, or a recurring plan in `IssueAndCharge` mode) is charged by `InvoiceAutoCharge` (Invoicing.Core, an `IInvoiceObserver` and an `ITransactionEventHandler`) when it is issued: it schedules the charge of its transaction to the payer's default saved card through `ISavedPaymentMethodChargeService` ([Transactions](transactions#charging-on-a-schedule-with-retries)) on the morning of the due day in the site's time zone, or charges it at once when it is due on issue. A declined card is retried on the ledger's retry schedule. When the payer kept no card that can be charged (a guest payer never has one), or the retries run out (`AutoChargeAbandonedAsync`), the invoice is sent to the payer with `IInvoiceSender` instead.

## Billing work and costs

<YouTube video="invoicing-billing-time-expenses-and-usage" title="Video overview of billing expenses, tracked time and usage" />

With **Invoicing Billing**, work and costs are billed through billable sources (`IBillableSource`): each offers what is unbilled (`BillableCandidate`), records the invoice line that bills an item, and lets it go. `IBillingService` (`DefaultBillingService`) adds chosen items to a draft as lines (source type `billable:{source}`, the item's id; the item's day as the line's service dates) and keeps the invoice's `BilledItems` (source, id, line). `BillingInvoiceHandler` keeps them in step: a draft saved without an item's line lets it go, a draft deleted or an invoice voided lets all of them go, and a credit note that credits all of a line lets its item go.

- **Charges** (`charges`): `BillableItem` (Invoicing.Abstractions, `BillableItemIndex`) is a charge kept to bill a customer later: the party, kind (expense, time, service, item, fee), day, description, quantity and unit, cost, markup percent (billed at cost plus markup, rounded to the cent), currency and tax category. **Commerce** → **Unbilled Charges** lists, adds and edits them (**Create invoices and change drafts**); a billed charge can't be changed or deleted.
- **Time** (`time`, with Time Tracker): ended Time Tracker entries of one person in a period, not billed yet, at an hourly rate given when billing; each becomes a time line in hours. `TimeEntry` gains `BilledInvoiceId` and `BilledLineId` (`ITimeTrackerService.SetBilledAsync`), and Time Tracker refuses to change or remove billed time. There is no second record of the time.

A charge's **Tax category** is picked from the Taxation tax categories (`DocumentLinesEditorContext.GetTaxCategoriesAsync`, as on document lines), or typed when there are none. A draft invoice's page has an **Unbilled work** card: the customer's unbilled charges in the invoice's currency to **Add the Charges Chosen**, and with Time Tracker, **Find Time** for a person, days and rate, then **Add the Time Chosen**. A recurring plan with **Also bill the customer's unbilled charges** (`RecurringPlan.BillUnbilledCharges`) adds the charges up to each run's day.

### Billing review

`IBillingReviewService` (`BillingReviewService`) is the one place billable work becomes invoices. Every `BillableItem` has a review state (`BillableReviewState`: Waiting, Approved, NonBillable, Deferred, Posted), what billing review did to it with the values before and after (`Adjustments`), and the subject, agreement, project and, for a total, the period it bills (`BillableItemReviewIndex`, one row per item). Agreements Billing, time posting, Projects milestone billing and Expense Billing all make billable items; none posts them.

- **Commerce** → **Billing Review** (`/Admin/commerce/billing-review`, `ReviewBilling`) lists the queue in an admin list with account, agreement, project, period, source and state filters: approve, adjust (quantity, description, and the price with `AdjustBillableRates`; a reason is required), mark non-billable, defer to a day, reopen, singly or in bulk. The bulk actions are in the list's **Actions** menu; marking non-billable, deferring and reversing ask for an optional reason in a dialog (the `list-management-ui` prompt described in [Resources](resources.md)).
- **Post to Invoices** (`/Admin/commerce/billing-review/post`, `PostBilling`) puts the approved items dated on or before a cut-off day on draft invoices (source type `BillingReview`): one draft per bill-to, currency and the bill-to's `IInvoiceGroupingPolicy` key. `Combined` and `Subject` are built in; Agreements Billing adds `Agreement` and Projects Billing adds `Project`. A party's billing profile names its policy (`PartyBillingProfile.InvoiceGroupingPolicy`), else the default in the settings (PSA sites set it on **Settings** → **PSA**). Posting takes a tenant lock and re-reads each item, so two postings at once post an item once.
- **Reverse** takes posted items off their draft, back to Approved, before the invoice is issued.
- **One hour billed once.** An agreement's overage total for a period and the time entries posted one by one for the same agreement and period bill the same time. Billing review decides when posting: the entries win while neither is on an invoice; once one side is invoiced, the other is marked non-billable with the reason.
- **Posting rules** (`BillingPostingRule`, **Commerce** → **Billing Posting Rules**, `ReviewBilling`): for a trusted source, approve its waiting items up to an amount, and optionally post them at once. The **Billing Posting Rules** recipe and deployment step (`BillingPostingRules`) carries them.
- Workflow events **Billable Items Reviewed**, **Billing Posted** and **Billing Posting Rule Changed**; tasks **Approve Billable Items**, **Mark Billable Items Non-Billable**, **Defer Billable Items** and **Post Billing**. The **Billing review items** data set lists the queue with prices and amounts, so the whole set needs `ReviewBilling`.

### Usage meters and tiers

<YouTube video="invoicing-recurring-invoices" title="Video of billing usage on a recurring plan" start={198} end={235} />

<YouTube video="invoicing-billing-time-expenses-and-usage" title="Video of usage meters and recording usage" start={227} end={320} />

Invoicing Billing also bills usage. A `UsageMeter` (Invoicing.Abstractions, `UsageMeterIndex`) has a name, a `Code` usage is recorded with (lowercase, unique, such as `api-calls`), a `Unit` printed on invoices and an `Aggregation`: **Sum** (calls made), **Maximum** (the most seats at once) or **Last** (storage at the end of the period). `IUsageService` (`DefaultUsageService`) records a `UsageRecord` (meter, party, quantity, when, event id) once per meter and event id, under a distributed lock, so a retry is never counted twice; a meter that is off, an unknown meter, no customer or a negative quantity is refused. `GetTotalAsync` adds up a customer's records in a period from `UsageRecordIndex` alone, as the meter says.

A recurring plan's `UsageCharges` (`RecurringUsageCharge`: meter, line name, tax category, `TierMode` and `Tiers`) bill a meter's usage **in arrears**: each run bills the period from the previous run up to the day before this one (midnight to midnight in the site's time zone), so the first run bills none. `UsagePricing.Price` prices the total by tiers (each an `UpTo` quantity and a `UnitPrice`, the last without a limit): **graduated** puts each band on its own `Usage` line at its tier's price (**API calls (1,000 – 5,000)**), and **volume** puts all of it on one line at the price of the tier it reaches. The lines carry the meter's unit, the period as their service dates and the source `UsageMeter`/meter id; the line name can carry the period like any plan line. A plan with only usage charges makes no invoice for a period without usage (the run is recorded as skipped). The plan editor validates the tiers (rising limits, only the last open, prices not negative).

**Commerce** → **Usage Meters** lists, adds and edits meters (**Create invoices and change drafts**). A meter's **Usage** page lists its latest 50 records in the site's time and records usage by hand (customer, quantity, when, an optional event id). With **Invoicing API**, `POST usage` records usage from another system. The **Usage meters** deployment step and the `UsageMeters` recipe step move the meters (not their usage).

## Late fees and debit notes

<YouTube video="invoicing-late-fees-and-statements" title="Video of late-fee policies, charging a late fee and keeping someone out of late fees" start={80} end={233} />

A party kept out of late fees (**Charge no late fees** on its account or customer page; see [Transactions](transactions#keeping-a-party-out-of-reminders-and-late-fees)) gets no fee on any invoice billed to it, besides an invoice's own **No late fees**.

With **Invoicing Collections** enabled, `LateFeePolicy` (Invoicing.Abstractions, a catalog record with `LateFeePolicyIndex`) says how late fees are charged: a fixed `Amount` or a `Percent` of what is still due, after `GraceDays`, once or again every `RepeatEveryDays` up to `MaxFees`, within `CapAmount` per invoice, while at least `MinimumBalance` is due; `Taxable` (otherwise the fee line is `OutOfScope`) and `SendDebitNote`. `LateFeePolicyHandler` refuses a policy with no name, no amount or percent, or a cap or count below one. **Commerce** → **Late Fees** lists and edits them (`CatalogAdminController`, both list layouts); they need **Manage invoicing settings**.

A late fee is its own document (ID16), never a line added to an issued invoice: `ILateFeeService` (`DefaultLateFeeService`, under the lock `Invoicing:LateFee:{invoiceId}`) charges the next step due under each enabled policy as a debit note, an `Invoice` with `Kind` `DebitNote`, `RelatedInvoiceId` the invoice (indexed as `InvoiceIndex.RelatedInvoiceId`, migration `UpdateFrom2Async`), `SourceType` `LateFee` and `SourceId` `{invoiceId}:{policyId}:{step}`, so a step is never charged twice. It reads the balance from the ledger right before each fee, takes one step per invoice and policy at a time, makes the draft, then issues it (and sends it) in a unit of work of its own, due on the day. A debit note is numbered in the invoice series, titled **Debit note** on its page, PDF and customer pages, and is paid, reminded and reported like any invoice. An invoice with `LateFeesExempt` (the editor's **No late fees**), a debit note, or one paid, void or within its grace gets none.

`LateFeeBackgroundTask` (**Invoice Late Fees**, hourly at quarter past) assesses up to 200 overdue invoices on the site's date. The invoice's page lists its late fees and, when it is overdue, offers **Charge the Late Fee Due Now** (**Issue invoices**); the debit note's page links back to the invoice. Recipes and deployment plans carry the `LateFeePolicies` step.

## Statements

<YouTube video="invoicing-late-fees-and-statements" title="Video of showing and e-mailing a customer statement" start={233} end={285} />

Also with **Invoicing Collections**, `IInvoiceStatementService` (`DefaultInvoiceStatementService`) builds a customer's statement (`InvoiceStatement`) in one currency from their issued invoices (void ones left out), their credit notes and the ledger:

- An **open-item** statement (`InvoiceStatementKind.OpenItem`) lists the invoices still owed on a day, oldest due first, with how many days late each is, and what is owed by age: not due yet, 1 to 30, 31 to 60, 61 to 90 and over 90 days.
- An **activity** statement (`Activity`) carries the balance from before its period, then lists what happened in it with the running balance: each invoice, debit note or deposit invoice issued (up), each payment, adjustment (a credit note that lowers the balance is the ledger's credit adjustment) and debt canceled on the ledger (down), each payment taken back or refund (up), and each credit note that refunded or kept the amount as credit (down). A negative closing balance is credit the customer holds. Entries take the day they happened in the site's time zone.

`BuildDocumentAsync` prints it as a business document of kind `InvoiceStatement` (with the site's business document template), and `SendAsync` e-mails it with its PDF (the `invoice-statement` e-mail kind, to the address on the customer's latest invoice unless one is given). Other currencies are named on the statement, each on one of its own. **Commerce** → **Statements** (`StatementsAdminController`, **View invoices**) picks the customer (any party kind), the kind, the period and the currency, shows the statement, and downloads its PDF or e-mails it.

## Draft orders and quotes

With the Orders feature on, Invoicing owns the documents of a draft order the store sends (decision ID2), and the order keeps **one debt and one payment path, its own checkout**. `OrderDocumentsStartup` (`[RequireFeatures]` Orders) registers an `IOrderDocumentSender` (Orders.Core), so **Send invoice** on a draft order:

- **Issues an invoice from the order** (`OrderDocumentBridge.SendInvoiceAsync`): the order's lines, shipping and discounts, billed to the buyer, the order number as the reference, due on the order's **Pay by** date or the customer's term, `SourceType` `Order` and `SourceId` the order; numbered from the invoice series, its PDF and e-mail Invoicing's. Sending again sends the same invoice; an invoice that doesn't come to the order's total is left as a draft for staff. Its debt is the order's one amount owed.
- **Pays through the order.** `ITransactionPayUrlProvider` (Transactions.Abstractions) makes the invoice's pay links, reminders and the ledger's pay page send the payer to the order's pay page. When the order's checkout completes (`IOrderEventHandler.PaidAsync`, after the request saves), its payment is applied to the invoice's transaction (`ITransactionSettlementService`), which records the checkout on it so a refund of the order finds it. Shipping and tax the checkout adds are put on a **debit note** of the invoice, and the one payment settles both (`ApplyShareAsync`).
- **Charged less at the checkout.** A coupon the buyer applies at the order's checkout, or any checkout total below the invoice, is put on a credit note of the invoice that lowers its balance (**Reduce balance**): the discount beyond the invoice's own is spread over the lines it could apply to (not those excluded from discounts), each credit line keeping its invoice line's taxes, so the credit's tax is split by rate as the discount's was; anything else charged less is one amount out of scope of tax. A gift card or store credit that paid part of the order is recorded on the invoice as a payment. The invoice settles.
- **Follows the order.** Canceling the order voids its unpaid invoice; refunding it issues credit notes with the disposition **Refunded elsewhere** (`CreditNoteDisposition.RefundedElsewhere`: the refund is already on the ledger, each debt its share, so nothing more moves), first on the invoice, then on the debit notes for what its checkout added, each up to what it can still be credited. A refund of the whole invoice credits it line for line. A part refund is credited with the tax the order payment's tax snapshot gives it (`ITaxRefundCalculator`, as the checkout's own refund works it out), as one line per set of rates, with what the snapshot doesn't tax out of scope; with no tax on the snapshot, it is one amount. The invoice and its debit notes stay settled, so nothing is owed or chased again.
- **Credit notes keep the tax charged.** A credit note's lines keep the taxes they carry (`DocumentCalculationContext.KeepTypedTaxes`): the invoice line's, or the snapshot's rates, never today's tax rules. Only a line without taxes is taxed by the rules.
- **Paid only through the order.** An order's invoice can't be paid with other balances, or on its own through the ledger's checkout: the ledger's checkout refuses a transaction an `ITransactionPayUrlProvider` sends elsewhere, and the customer's **My invoices** page gives it its own **Pay** button to the order's checkout instead of a box to tick, with a note saying why.
- **The order says what happened.** The order page reads *Invoice INV-… emailed to …* when the invoice was e-mailed, or *Invoice INV-… made … but not emailed* when e-mail isn't set up (`OrderDocumentSendResult.Emailed` and `DocumentNumber`, kept as `OrderInvoice.NotEmailed` and `SentAs`); likewise for a quote sent as an estimate.
- **Quotes, with Invoicing Estimates on.** **Send quote** sends an Invoicing estimate made from the order (its expiry the quote's, `OnAcceptance` none). Accepting it on the estimate's page marks the quote accepted and sends the buyer to the order's pay page (`IEstimatePayLinkProvider`); once the order is paid, an invoice is issued from it and settled, and the estimate shows **Invoiced**. Declining the estimate turns the quote down and cancels the order; declining or canceling the order declines or cancels the estimate. Without Estimates, the order's quote keeps its own e-mail.

Without Invoicing, the draft order and its quote keep their own e-mails (`OrderInvoice`, `OrderQuote`).

## Orders paid on account

With the Orders feature on, an order whose whole balance is put on the ledger at checkout (paid on **account terms**, or **later**) gets an invoice. `OrderBalanceInvoiceHandler` hears the debt created (`ITransactionEventHandler.CreatedAsync` with the `Order` reference) and, after the request saves it, `OrderInvoiceBuilder` makes the invoice once (source `Order`, the order's id): the order's lines (each line's total over its quantity, so add-ons are kept), its shipping and its discounts, taxed by the invoice's tax providers for the order's billing and shipping addresses, billed to whoever owes the debt (the account, else the buyer), with the order number as the reference, the order's purchase order number and the debt's due date. It is issued **taking over the debt**: a draft whose `TransactionId` is already set is issued against that transaction instead of posting a second one, provided it is in the same currency, owes the same total to the cent, is still open and belongs to no other invoice; the transaction's timeline notes **Invoiced as INV-…**. When the totals differ (tax worked out differently, a discount the lines can't show), the invoice stays a draft for staff to correct and issue. A debt for part of an order (the rest paid by card) is not invoiced.

The ledger mirror finds an invoice from its transaction by the invoice that posted it or, for a debt it took over, by `InvoiceIndex.TransactionId` (`InvoiceTransactionLink`), so payments, refunds, cancellations and overdue on such a debt reach the invoice like any other.

## Exchange rates

With [Exchange Rates](exchange-rates) on and a reporting currency set, an invoice issued in another currency records the rate of its issue day (`ExchangeRate`, `BaseCurrency`), as does its ledger transaction or the debt it takes over; one in the reporting currency records 1, and one in a currency without a rate records none (logged). A credit note carries its invoice's rate. The **Invoices** and **Credit notes** data sets add **Reporting currency**, **Exchange rate**, **Total in reporting currency** and, for invoices, **Still due in reporting currency** (the amount at the issue day's rate, rounded to the cent; empty without a rate).

## Deferred debts: renewals and other checkouts

A debt a customer was let to pay later gets an invoice, as billing systems send one for every charge collected by invoice. `DeferredDebtInvoiceHandler` hears the debt created on the ledger and, after the request saves it, `DeferredDebtInvoiceBuilder` makes its invoice once (source id the transaction's) for two kinds of debt:

- **A renewal** (source `Renewal`, `InvoicingConstants.RenewalReferenceType`): an agreement no gateway bills (a subscription paid with **Pay Later**) has its next cycle's debt written on the ledger by its provider when the period ends: a transaction with a `Recurrence` whose `CycleNumber` is above 1.
- **What a checkout left owing for a purchase that is not an order** (source `CheckoutDebt`, `InvoicingConstants.CheckoutDebtReferenceType`): a debt with a `CheckoutSessionId`, written by a payment method whose capabilities say `DefersPayment` (Pay Later, account terms), for the first cycle when it recurs, such as a subscription or a membership bought on its own. An order's debt gets the order's invoice instead ([Orders paid on account](#orders-paid-on-account)), and a debt a card method left is not invoiced: the gateway's receipt stands.

The invoice has one service line named after what was bought at the debt's amount, and, when the debt bills a cycle, over the period it covers in the site's time zone (the last day being the day before the next period starts). It is billed to whoever owes the debt (the payer, else the user, with a guest's name and e-mail), due when the debt is, and issued taking the debt over, as an order's invoice is, so the customer owes once and the debt's reminders give the invoice's number. When the invoice does not come to the debt (tax worked out differently), it stays a draft for staff to correct and issue. `OrderInvoiceBuilder` never invoices a renewal's debt as its order. An invoice that took over a debt is corrected with a credit note rather than revised.

## Estimates

<YouTube video="invoicing-estimates" title="Video overview of estimates: writing, sending, revising, the customer's page, recording an answer and turning it into an invoice" />

With **Invoicing Estimates** enabled, `Estimate` (Invoicing.Abstractions) is a catalog record with the invoice's header and lines, `EstimateIndex`, and the commands of `IEstimateCommandService` (`DefaultEstimateCommandService`, each under the estimate's lock, idempotent, refusing with reasons):

- **Send** numbers a draft from the `Invoicing.Estimate` number series (`EST-{seq}` from 1001, passing over held numbers), works out its totals, sets its date and, when it has none, an expiry `EstimateValidDays` days later (**Settings** → **Commerce** → **Invoicing**, 30 by default), and locks it: `EstimateHandler` refuses any change to a sent estimate.
- **Accept** records the customer's typed name, the time, the address and the terms they were shown (`EstimateAcceptance`) while it is valid on the site's date, and invoices what the estimate's `OnAcceptance` says: nothing, the whole of it, or its deposit. **Decline** records an optional reason.
- **Revise** starts a draft copy numbered after it when sent (`EST-1001-2`); the estimate it revises is canceled and points at it. **Cancel** withdraws one that was not invoiced.
- **Convert** makes a draft invoice: `Full` copies the lines (`SourceType` `Estimate`, `Reference` the estimate's number) and marks it `Invoiced`; `Deposit` makes a `Prepayment` invoice with one `Deposit` line of the deposit percent or amount. Converting again returns the invoice made the first time.
- **Expire**: `EstimateExpiryBackgroundTask` (hourly) expires the sent estimates whose expiry date has passed in the site's time zone.

`IEstimateObserver` hears sent, accepted, declined, expired and converted. The admin pages are **Commerce** → **Estimates** (an `AdminList`, the draft editor with the invoice's line rows, and the estimate's page with the document, its history, the actions and the customer's link). The customer's page is `estimates/view/{token}` (`EstimateShareLinkService`, signed), where they read it, download its PDF, and accept or decline it while it is valid. `EstimateSender` e-mails it (the `estimate-sent` kind, with the PDF and the link); without e-mail, **Mark sent** numbers it so its link can be shared. The PDF and pages render through `IInvoiceDocumentBuilder` (business document kind `Estimate`, with **Valid until**, the deposit asked and the acceptance). Workflows get **Estimate Sent**, **Accepted**, **Declined**, **Expired**, **Estimate Approval Requested**, **Estimate Approval Decided** and **Estimate Section Converted**, and the tasks **Submit Estimate for Approval** and **Convert Estimate Section** (fields Estimate id, Section id, Make; outcomes Done, NotFound, Failed); webhooks get `estimate.sent`, `estimate.accepted`, `estimate.declined`, `estimate.expired`, `estimate.converted` and `estimate.section_converted`; recipes and deployment plans the `Estimates` step; the Invoicing data source the **Estimates** data set. Permissions: **View estimates** (the pages, the PDF and the data set) and **Manage estimates** (create, send, revise, cancel, record an answer, invoice; making the invoice also needs **Create invoices and change drafts**). Neither lets a user see invoices.

### Quotes: sections, options, recurring and labor lines

An estimate is also the quote of the PSA (plan M10); there is no second quote record. Its lines are grouped into **sections**: a `Section` line is a heading and the lines after it, up to the next heading, are its section; the lines before the first heading are the main section (`EstimateSections.MainSectionId`, `main`). `EstimateSections` (Invoicing.Abstractions) reads them for every page and command.

A line's `EstimateOptions` (`EstimateLineOptions`, empty on invoices) holds what only a quote needs:

- `Optional` and `Selected`: the customer may leave the line out, or, on a heading, the whole section. A line or section left out is not in the totals and is not invoiced or converted.
- Kind `Recurring` (`DocumentLineKind.Recurring`) with `Recurrence` (`Frequency` `Month`, `Quarter` or `Year`, and `TermMonths`, empty until stopped): billed each period, never in the one-time totals.
- Kind `Labor` with `WorkRoleId` and `TimeStageId`: with **Rates** on, `RatesEstimateLinePricer` (an `IEstimateLinePricer`, registered with `AddEstimateLinePricer`) prices an hour from the rate cards for the customer, on the estimate's date, in its currency (`IRateResolver`), and keeps the price and card (`RatedUnitPrice`, `RateCardId`); a price typed over the one the cards gave is kept, and clearing it prices the line again. An invoice made from the estimate bills labor as `Time`.
- `UnitCost`: what one unit costs, typed by people with **View cost rates**, kept for the margin and never shown to the customer.
- `ConversionTarget`, on a heading: what accepting the estimate turns the section into (see below).

`EstimateCalculation.ApplyAsync` runs the pricers and works out the one-time lines in the offer with the document's charges (`Totals`, `Taxes`), the recurring lines in the offer per frequency (`RecurringTotals`) and what they come to each month (`MonthlyRecurringTotal`, a quarter divided by three, a year by twelve; indexed), and the amounts of the lines left out. **Make the Invoice** and progress invoicing bill only the one-time lines in the offer. The editor's rows have a **Quote Options** button with these fields (the script keeps recurring lines and the lines left out out of the running total); the PDF and pages mark optional lines and recurring lines and print the recurring totals under the one-time total.

### Margin approval

`IEstimateMarginService` (`DefaultEstimateMarginService`) works out what the lines in the offer bring in (net of tax and every discount, one period of each recurring line), what they cost (quantity times unit cost; a line without a cost counts as costing nothing and is counted), the margin in percent, and the discount in percent of the list price. `EstimateApprovalSettings` (**Settings** → **Commerce** → **Invoicing**, card **Estimate Approval**; `EstimateApprovalSettingsSchema` for the Settings recipe step) sets the lowest margin and the highest discount sent without approval.

**Send** refuses an estimate past either threshold (`EstimateCommandResult.NeedsApproval`) unless its offer was approved as it is. `SubmitForApprovalAsync` makes it `PendingApproval` and keeps an `EstimateMarginApproval` with the margin, the discount, the reasons and a fingerprint of the offer (`EstimateDocumentHash.ComputeOffer`: currency, customer, lines with prices, discounts, costs and choices, charges). `DecideApprovalAsync` approves or rejects it (a rejection needs a note; whoever submitted it can't approve it) and makes it a draft again; a change to the offer after approval needs approval again. With **Approvals** on, the approval type `Estimate` (`InvoicingConstants.ApprovalTypes.Estimate`, amount conditions) asks for a decision when it is submitted, its handler refuses a decision on an offer that changed, and the decision moves the estimate on after it is saved. People with **Approve estimate margins** can also decide on the estimate's page. The page has an **Approval** card, and a **Margin** card for people with **View cost rates**.

### Signature

The customer's page `estimates/view/{token}` lists the optional lines and sections with **Update Totals** (`ChooseOptionsAsync`, while the estimate can be answered), asks for the name and a tick, and accepts with **Accept and Sign**. Accepting records `EstimateSignature`: the typed name, the time, the SHA-256 of the estimate's id and the address (`IpHash`), and the SHA-256 of the document as the customer chose it (`EstimateDocumentHash.ComputeDocument`: number, dates, customer, lines and choices, charges, taxes, one-time and recurring totals, deposit, notes and terms; never a cost). The admin page shows the signature and whether the estimate still matches it; the PDF prints the fingerprint. The page and its PDF are built from `EstimatePublicCopy.ForCustomer`, which keeps no cost, rate card, approval, staff note or history. With Orchard Core's **Rate Limits** on, the page and its accept, decline and option endpoints are in the `estimate-public` group (60 calls a minute per address).

### Conversions

`IEstimateConversionTarget` (`Name`, `CanConvert(estimate, section)`, `ConvertAsync(estimate, section)`; `AddEstimateConversionTarget`) turns a section of an accepted estimate into another record. `ConvertSectionAsync(estimateId, sectionId, targetName)` runs a target once per estimate and section, under the estimate's lock and in its own unit of work, and records an `EstimateConversionRecord` in `Conversions` (`Target`, `TargetRef` as `Kind:Id`, `Status`, `Attempts`); converting again returns it. A target that makes nothing is recorded as `Failed` with the reason and can be tried again from the estimate's **Sections** card. Accepting converts each section whose heading names a target, after the acceptance is saved. Agreements Billing registers `Agreement`: the section's recurring lines become a draft agreement's recurring lines at their frequency and cost.

### Opportunities

An estimate keeps the opportunity it quotes (`OpportunityId`, indexed; `EstimateQuery.OpportunityId`). **Create** takes `billTo` and `opportunityId`. With the Omnichannel **CRM** feature on, the opportunity editor has a **Quotes** card and **Create Quote**; see [CRM](../omnichannel/crm.md#opportunitypart).
### Progress invoicing

<YouTube video="invoicing-estimates" title="Video of turning an estimate into an invoice" start={324} end={374} />

`IEstimateCommandService.InvoiceProgressAsync(estimateId, percentByLine)` invoices part of a sent or accepted estimate: each line chosen goes on a draft invoice at the percent given of its quantity (and of a fixed discount), named **Design (30%)**, with the estimate line as its source. `GetInvoicedPercentsAsync` works out how much of each line is invoiced from the estimate's invoices that are not void, so a void invoice gives its share back. A line is never invoiced past 100%; the estimate becomes **Invoiced** once every line is; and once part is invoiced, **Make the Invoice** (the whole estimate) is refused. The estimate's page has an **Invoice in part** card with each line's percent invoiced and a percent to invoice now.

## Recurring plans

<YouTube video="invoicing-recurring-invoices" title="Video overview of recurring invoices: the plans list, the schedule, who and what it bills, starting the plan, pausing, resuming and canceling" />

With **Invoicing Recurring** enabled, `RecurringPlan` (Invoicing.Abstractions) is a catalog record with the invoice's header and lines and a schedule: a recurrence rule (RFC 5545, expanded by the [Calendars](calendars) recurrence engine), a start date, an optional end date and number of runs, what each run does (`Mode`: `Draft`, `Issue`, `IssueAndSend` or `IssueAndCharge`), and an optional price rise (a percent every so many runs). `RecurringPlanIndex` keeps its status and next run; `RecurringPlanHandler` refuses a plan with no name, a rule that does not parse, an end before its start, or lines out of range.

`IRecurringPlanService` (`DefaultRecurringPlanService`, each command under the plan's lock):

- **Activate** starts a draft plan on its first occurrence; **Pause** stops an active one; **Resume** carries on from today, skipping what was missed while paused; **Cancel** stops it for good.
- **Run** makes the invoice of each occurrence due by the site's date, up to 12 per plan at a time, so a plan started in the past catches up a year at most per sweep. Each invoice has `SourceType` `RecurringPlan` and `SourceId` `{planId}:{yyyy-MM-dd}`: an occurrence that already has one is recorded as skipped, never invoiced twice. The invoice copies the plan's bill-to, lines and terms, bills the period from the occurrence to the day before the next one (`ServiceStart`, `ServiceEnd`, and on each line), and writes the period into the line names and descriptions and the notes: `{{ period.start }}`, `{{ period.end }}`, `{{ period.month }}`, `{{ period.year }}`, or `{{ period.start | date: "MMMM yyyy" }}` with a .NET date format.
- The draft is saved first; issuing and sending run in a unit of work of their own, so a run that can't issue keeps its draft and is recorded as **Failed** with the reason, and the plan moves to its next occurrence. `IssueAndCharge` marks the invoice `AutoCharge` for the saved-method charge.
- The plan completes after its last run (end date or number of runs). `GetUpcoming` lists the next occurrences.

`RecurringInvoiceBackgroundTask` runs the due plans every 30 minutes on the site's date. `IRecurringPlanObserver` hears an invoice generated and a run failed. The admin pages are **Commerce** → **Recurring Invoices**: an `AdminList` with a status filter, the editor (the schedule, the bill-to and the invoice's line rows), and the plan's page with its next runs, the runs it made with links to their invoices, and **Start the Plan**, **Run What Is Due Now**, **Pause**, **Resume From Today**, **Cancel the Plan** and **Delete** (a draft only). A draft may be saved half done, but **Start the Plan** refuses a plan with nothing to bill (no line or usage charge) or no one to bill (no customer, name or e-mail). A change to a running plan applies to the runs after it. Workflows get **Recurring Invoice Generated** and **Recurring Run Failed**; webhooks get `recurring-plan.invoice-generated` and `recurring-plan.run-failed`; recipes and deployment plans the `RecurringPlans` step; the Invoicing data source the **Recurring plans** data set. Permission: **Manage recurring invoices** (security critical, since its plans issue and charge on their own).

## API

With **Invoicing API**, invoices are on the commerce JSON API (`api/commerce/v1`, the `Api` authentication scheme with an API token, Problem Details errors, `Idempotency-Key` on the commands; see [Commerce API](commerce-api#authentication)). `InvoicingApiEndpoints`:

| Method and path | Permission | What it does |
| --- | --- | --- |
| `GET invoices` | View invoices | Lists invoices newest first, by `status`, `settlement`, `billTo` (a party such as `User:42`) and `q`, with `skip` and `take`. |
| `GET invoices/{id}`, `GET invoices/by-number/{number}` | View invoices | An invoice with its lines, tax breakdown, totals and amounts paid, credited and due. |
| `POST invoices` | Create invoices and change drafts (and Issue invoices with `issue: true`) | Drafts an invoice from `billTo` (a party, or a name and e-mail), `currency`, `lines` and the header, worked out by the store's tax and rounding; `issue: true` issues it too. `201 Created`. |
| `POST invoices/{id}/issue` | Issue invoices | Issues a draft; again returns the issued invoice. |
| `POST invoices/{id}/send` | Create invoices and change drafts | E-mails it with its PDF and pay link, to `to` when given. |
| `POST invoices/{id}/void` | Void and write off invoices | Voids an open invoice with nothing paid, with a `reason`. |
| `POST invoices/{id}/payments` | Record invoice payments | Records a payment taken elsewhere (`amount`, `method`, `reference`, `note`) on the ledger; the invoice returned shows it. |
| `GET invoices/{id}/pdf` | View invoices | The PDF archived at issue, or printed now. |
| `POST usage` (with Invoicing Billing) | Create invoices and change drafts | Records usage: `meter` (its code), `customer` (a party), `quantity`, `occurredAt` and `eventId`. Sending an event id again returns the first record with `alreadyRecorded: true`. A refused record answers `400`. |
| `GET me/invoices`, `GET me/invoices/{id}` | View own invoices | The signed-in customer's issued invoices and those of the accounts they pay for (`IInvoiceVisibilityService`); another's, or a draft, is not found; staff's note and the source are left out. |

A refused command answers `409` with the code `invalid-state` and the reasons; a draft that doesn't validate answers `400` with the fields.

## AI tools

<YouTube video="ai-agents-customers-accounts-and-billing" title="Video of asking the Invoicing Agent about invoices" start={211} end={258} />

The four tools belong to the **Invoicing Agent**: tick it on the profile, and give the role **Access AI agent - Invoicing Agent**.

With the AI feature on, `InvoicingAIToolsStartup` registers four tools in the **Invoicing** group, which administrators tick on an AI profile's Capabilities tab (they are not safe for anonymous visitors). Each acts as the signed-in user and answers *not allowed* without a signed-in user holding the permission:

| Tool | Permission | What it does |
| --- | --- | --- |
| `findInvoices` | View invoices | Invoices by state (draft, open, overdue, paid, void, uncollectible, pendingApproval) and part of the number, customer or reference, newest first (up to 25): number, customer, total, still due, dates, overdue. |
| `summarizeReceivables` | View invoices | What open invoices still owe per currency: total, overdue, aging (not due, 1–30, 31–60, 61–90, over 90 days) and the five customers who owe most, from up to 1,000 open invoices (`partial` says when there were more). |
| `draftInvoice` | Create invoices and change drafts | A draft from a customer (a party, or a name and e-mail), currency, reference and lines of description, quantity and unit price, worked out like any draft; it never issues, and returns the draft's id, total and admin link. |
| `sendInvoiceReminder` | Create invoices and change drafts | E-mails an open invoice that still owes something to its customer again, with its PDF and pay link (`IInvoiceSender`), found by number or id. |

## Workflows and webhooks

`IInvoiceObserver` hears what happens to an invoice once it is saved: a draft created (`InvoiceHandler`), issued, voided, written off and reinstated (the commands), sent (`IInvoiceSender`), opened by the customer for the first time (`InvoiceViewTracker`), a payment reaching it and its being paid in full (`InvoiceLedgerSync`, when the mirror raises `AmountPaid` or settles it), overdue (when the ledger finds its transaction overdue and the invoice is still open) and credited (`ICreditNoteCommandService`). Every member has a default that does nothing. `InvoiceObserverNotifier` calls them, logging an observer that fails; a change queued in the session (created, payment, paid, overdue) is told after the request saves it, through `DeferredWork` (`invoicing_observers`), with the invoice read again. A credit is not a payment: crediting an invoice in full raises Credit Note Issued, not Paid.

With **Workflows** enabled, `InvoiceWorkflowObserver` starts the events **Invoice Created**, **Invoice Issued**, **Invoice Sent**, **Invoice Viewed**, **Invoice Payment Received**, **Invoice Paid**, **Invoice Overdue**, **Invoice Voided** and **Credit Note Issued** (category **Invoicing**), after the request's work is saved and correlated by the invoice's id. The input holds the invoice: `InvoiceId`, `Number`, `Kind`, `Status`, `Settlement`, `Delivery`, `Currency`, `Total`, `TaxTotal`, `AmountPaid`, `AmountCredited`, `AmountDue`, `BillToKind`, `BillToId`, `BillToName`, `BillToEmail`, `IssueDate` and `DueDate` (ISO dates), `TransactionId`, `SourceType`, `SourceId` and `OwnerId`; a payment adds `Amount`, a void `Reason`, a credit `CreditNoteId`, `CreditNoteNumber`, `CreditNoteTotal`, `Disposition` and `Reason`.

The tasks run the commands staff run. Their fields are Liquid, amounts are written with a dot, and each writes the invoice and the command's `Errors` to the workflow output under **Output name** (`Invoice` when empty):

| Task | Fields | Outcomes |
| --- | --- | --- |
| **Create Invoice** | Bill to (`Kind:Id`), Currency, Description, Amount, Reference | Done, Failed |
| **Issue Invoice** | Invoice id | Done, NotFound, Failed |
| **Send Invoice** | Invoice id, To | Done, NotFound, Failed |
| **Record Invoice Payment** | Invoice id, Amount (what is due when empty), Payment method, Reference, Note | Done, NotFound, Failed |
| **Void Invoice** | Invoice id, Reason | Done, NotFound, Failed |
| **Create Credit Note** | Invoice id, Reason, Disposition (`ReduceBalance`, `Refund` or `CustomerCredit`) | Done, NotFound, Failed |

Create Invoice drafts one line; Issue Invoice issues it. Create Credit Note credits everything still creditable and issues the credit note. With CrestApps Recipes, each activity has its schema for the `WorkflowType` step.

With **Commerce Webhooks** enabled, `InvoiceWebhookObserver` publishes `invoice.created`, `invoice.issued`, `invoice.sent`, `invoice.viewed`, `invoice.payment-received`, `invoice.paid`, `invoice.overdue`, `invoice.voided` and `credit-note.issued` (`InvoicingConstants.WebhookEvents`), with the invoice in `data.invoice` and the event's own values (the payment's `amount`, the void's `reason`, the `creditNote`) in `data.details`. Each event id is stable (such as `evt_invoice-issued_{invoiceId}`), so a receiver drops a repeat.

## Recipes and deployment

With **Deployment** enabled, the **Invoices** and **Credit notes** deployment steps export every invoice and credit note, drafts and issued, with everything they hold (number, lines, totals, history, when they were created and by whom) but the storing site's document id. The `Invoices` and `CreditNotes` recipe steps import them through `InvoicingDocumentImporter`:

- an issued document keeps its number and never posts to the ledger: its transaction travels with the ledger's own step;
- an issued document the site already has is kept as it is, since after issue only the document commands change it;
- a draft the site has is replaced, in the same stored document;
- a document whose number another document of the site holds is refused, as is an issued one without a number, and the step reports a recipe error.

The **Invoices** step's **Also export the transactions the invoices posted** option (`IncludeTransactions`, on by default) writes a Transactions step (see [Transactions](transactions#moving-the-ledger-between-sites)) with those transactions, their payment attempts and refunds, before the invoices, so an open invoice can be paid where it is imported. The two steps import in either order: neither needs the other to be there first.

An open invoice whose transaction is not on the site (`InvoiceLedgerAvailability`) can't be paid, reminded or mirrored there. Its admin page says so, with the transaction's id, and offers no void, write-off or credit note, which change the transaction; My invoices, its page and its share link show no way to pay, and paying several leaves it out; the e-mail has no pay link. It is logged once per transaction while the site runs, and nothing throws. Importing the transaction makes it payable.

Issuing passes over a number an imported document already holds, so the site's series never gives it twice (`UnusedDocumentNumbers`; the issue fails after 1,000 held numbers in a row). Import the invoices before their credit notes. Payment terms, document templates, number series settings and invoicing settings have their own steps (Payment Terms, Business Document Templates, and the Settings step with the `NumberSeriesSettings` and `InvoicingSettings` schemas). With CrestApps Recipes, each step has its schema.

## Reports and the data source

With **Data Pipelines Core** enabled (Report Builder, data pipelines), the **Invoicing** data source (`CommerceReportDataSets.InvoicingSource`) has four data sets, each needing **View invoices**:

| Data set | One row per |
| --- | --- |
| **Invoices** | Invoice: number, kind, status, payment status, delivery, reference, purchase order, term, totals, paid, credited and still due, bill-to, issue and due dates, and when it was created, issued, sent, viewed and voided. `TransactionId` refers to the Transactions data set. |
| **Invoice lines** | Line of an issued invoice, with the invoice's number, status, currency, issue date and bill-to. |
| **Invoice taxes** | Tax of an issued invoice at one rate: amount taxed and tax. |
| **Credit notes** | Credit note: number, the invoice it credits, how it was given back, totals and the amounts applied, refunded and kept as credit. |

With **Reports** enabled, six coded reports under **Reports** → **Commerce**, each needing **View invoices** and summing per currency:

| Report | Shows |
| --- | --- |
| **Receivables Aging** | What open invoices still owe today (in the site's time zone), per customer: not due yet, 1 to 30, 31 to 60, 61 to 90 and over 90 days past the due date (the issue date when there is none). |
| **Invoice Register** | Every invoice issued in the period, by issue date and number, with its status, tax, total, paid, credited and still due. |
| **Payments Collected** | The payments recorded in the period on the transactions invoices posted, by method, and each payment and refund; a payment taken back doesn't count. |
| **Invoiced Sales by Customer** | Invoiced before and after tax per customer, less the credit notes issued in the period. |
| **Invoiced Sales by Item** | Quantity and amount before tax per product, SKU or line name, after discounts and less credit note lines. |
| **Invoiced Tax Summary** | Amount taxed and tax per tax and rate, less what credit notes gave back; untaxed lines appear at 0%. |

The period reports default to the last 30 days. Voided invoices count for nothing in the sales and tax reports. The documents are read 500 at a time through the index columns (`IssuedUtc`, `Status` and `AmountDue`, and the transactions' `ReferenceType` and `UpdatedUtc`). The name of an offline payment method comes from `OfflinePaymentMethodText` (Transactions.Core), shared with the Transactions pages.

## Personal data

`InvoicingPersonalDataContributor` (an `ICommercePersonalDataContributor`) takes part in privacy requests, such as erasing or exporting a customer under **Commerce** → **Customers**. A person's documents are the invoices billed to them as a user, to their customer records (`IPartyMembershipService`) or to them as a guest, and those billed to one of their e-mails (the `BillToEmail` index column, lower case) without a business account; invoices billed to a business account are the business's records and are left alone. Each invoice's credit notes come with it.

- **Export** adds an `Invoice` or `CreditNote` record per document: number, currency, total, issue date, bill-to name, e-mail, phone, address and tax id, and the status, paid and due amounts and due date of an invoice.
- **Erasure** clears the bill-to's contact (name, e-mail, phone, address), shipping address and copy addresses, and scrubs the person from the notes, reference and history. It keeps numbers, amounts, dates, tax ids and the archived PDFs of issued documents, which the business must keep, and adds a warning to the result that says so. The invoice's page then shows **No name kept** for the bill-to.

The contributor does not take part in the guest retention expiry. Invoices saved before the `BillToEmail` column was added are found by e-mail once they are saved again.

## Tax

Everything about tax is the [Taxation](taxation) module's, which the Invoicing feature depends on. Invoicing's calculator works out each line's net and spreads the document discounts; it asks the `IDocumentTaxProvider`s in order for the lines' taxes, and Invoicing registers `TaxationDocumentTaxProvider` itself: it builds a `TaxCalculationContext` from the lines (the line discount as an amount, services as `Service` items), the bill-to's party tax profile (`IPartyTaxProfileService`) and its shipping address, and maps the tax lines back, the rate in percent. Taxation's `ITaxBreakdownCalculator` then works out the breakdown (see [Taxation: document tax breakdown](taxation#document-tax-breakdown)), which the calculator writes back to the lines, charges and totals. It rounds at the site's level, **Settings** → **Commerce** → **Tax Calculation** (see [Taxation: rounding](taxation#rounding)), the one the checkout rounds at, so a cart and an invoice with the same lines come to the same tax. A line the rules give no tax is untaxed; there is no typed-tax path of Invoicing's own. A credit note keeps the taxes its lines carry (`DocumentCalculationContext.KeepTypedTaxes`), so it credits the tax charged; its refunds use `ITaxRefundCalculator`. Charges keep the taxes typed on them. A document without a currency yet (a draft order in the admin) is left to its typed taxes rather than refused.

## Settings

<YouTube video="invoicing-settings-and-automation" title="Video overview of the invoicing settings, approvals, workflows, the AI assistant, reports and deployment" />

`InvoicingSettings` (**Settings** → **Commerce** → **Invoicing**, group `invoicing`, permission **Manage invoicing settings**): the default payment term (none means due on issue), the default currency, whether prices include tax, whether customers may pay part of an invoice, whether sending a draft issues it, whether an issue date after today is allowed (`AllowFutureIssueDate`, off), whether invoices must be dated in the order they are numbered (`ChronologicalIssueDates`, off), cash rounding, how long share links last, and the default notes, terms and footer. With CrestApps Recipes, `InvoicingSettingsSchema` describes them for the Settings step.

## Permissions

| Permission | Lets a user |
| --- | --- |
| **View invoices** | See every invoice and credit note. Implied by every permission below that changes invoices; not by the estimate permissions. |
| **View estimates** (`ViewEstimates`) | See every estimate: **Commerce** → **Estimates**, an estimate's page and PDF, an opportunity's **Quotes** card, the Estimates data set and the `estimate` AI record kind (with Invoicing Estimates). Implied by **Manage estimates**, **Approve estimate margins** and **View invoices**, so quoting doesn't open every customer's invoices. |
| **View invoices of the accounts one looks after** (`ViewAccountInvoices`) | See, on **Commerce** → **Invoices**, an account's page and the invoices, invoice lines and invoice taxes data sets, only the invoices billed to the accounts whose account team names the user as owner or member (`IAccountScopeService` of the Account Team feature; none without it). Implied by **View invoices**. `IInvoiceAccessService` gives the scope. |
| **Create invoices and change drafts** | Create invoices and change and delete drafts. |
| **Issue invoices** | Issue drafts (security critical). |
| **Void and write off invoices** | Void, write off and reinstate (security critical). |
| **Issue credit notes** | Issue credit notes (security critical). |
| **Record invoice payments** | Record payments received outside the site (security critical). |
| **Manage invoicing settings** | Change the settings. |
| **Manage estimates** | Create, send, revise and cancel estimates, record the customer's answer, convert their sections, and invoice them (with Invoicing Estimates). |
| **Approve estimate margins** | Approve or reject estimates whose margin or discount crosses a threshold (with Invoicing Estimates). |
| **Manage invoicing settings** (Collections) | Also lists and edits the late-fee policies. |
| **Manage recurring invoices** | Create, start, pause, resume, cancel and run recurring plans (security critical; with Invoicing Recurring). |
| **View own invoices** | See the invoices billed to them and to the parties they have billing access to. |

Administrators and store managers get every permission; authenticated users get **View own invoices**. None of the changing permissions implies another.
