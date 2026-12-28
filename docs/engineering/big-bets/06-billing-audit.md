# 06. Billing audit: work done and never invoiced

Status: plan, not started (2026-12-28). Nothing described under "Work" is built. Checked against `main` at 159a3d2b and against PR #1558 (the PSA platform) at its head on that date, 22254a304, with its open stacked pull requests #1705, #1712, #1715, #1716, #1717, #1719 and #1722 looked at for what they would change here (section 12 says how closely).

This delivers a billing audit for an IT services firm: it compares what the firm delivered (seats, devices, licences, hours, expenses, products) with what its contracts say and with what it invoiced, and lists each difference with the evidence, an owner and a prepared correction. It works inside the CrestApps PSA, and also for a firm that keeps its current tools and only uploads their exports. Maintainer's decision: build it, after the PSA module (PR #1558) is merged. So the entry condition of every phase below is that #1558 is in `main`; section 6 lists what could technically start earlier (the default is that nothing does) and which planned packages on top of that branch each phase should wait for.

**How facts are marked.** `[main]` was read in `main` and is stable. `[PR]` was read only in the PR #1558 branch, is not merged, and may change; item 06-P0-1 re-checks every one of them. `[stack]` comes from a pull request or a package planned on top of that branch. Files of a pull request are written as code, not as links, because they don't exist on `main`.

## Contents

- [1. Outcome and limits](#1-outcome-and-limits)
- [2. What exists today](#2-what-exists-today)
- [3. Gaps](#3-gaps)
- [4. Definition of complete](#4-definition-of-complete)
- [5. Design and where the code goes](#5-design-and-where-the-code-goes)
- [6. Work](#6-work)
- [7. Tests](#7-tests)
- [8. Risks and the hardest part](#8-risks-and-the-hardest-part)
- [9. What needs a person](#9-what-needs-a-person)
- [10. Dependencies and shared work](#10-dependencies-and-shared-work)
- [11. Open questions](#11-open-questions)
- [12. Assumptions and what was not verified](#12-assumptions-and-what-was-not-verified)

## 1. Outcome and limits

**What a firm can do when this is complete**

1. Upload exports of its tools (monitoring, licences, tickets and time, contracts, invoices, supplier bills), or read them through a data connection, or use the records it already has in CrestApps, in any mix.
2. Confirm once which customer, product and device in one system is which in another. The answer is remembered.
3. Run the audit for a month and read a list of findings: too few billed, never billed, contract line not invoiced, discount that should have ended, cost rise not passed on, time or expenses stuck, work after a contract ended, wrong part-month, wrong tax category, and also what was billed twice or too much.
4. Open a finding and see every row behind it, the arithmetic, and which exceptions were considered.
5. Dismiss it with a reason that is remembered, assign it, or prepare the correction: a billable item that waits in billing review, a contract change that waits for approval, a draft credit note, or a line in a file for the invoicing tool the firm keeps.
6. Follow each correction until it is invoiced and paid, and report what was found, invoiced and paid, per currency.
7. Before switching to the CrestApps PSA, compute past months in CrestApps and compare them with the invoices the old tool sent, line by line, to the cent before tax.

**Not included**

- It never issues, sends, charges or posts anything. Every correction stops at a draft, a review queue or an approval that a person decides.
- It is not a second billing engine. What an agreement bills stays with Agreement Billing, and what unbilled work becomes an invoice stays with billing review.
- No revenue recognition and no ledger entries of its own (S6, project 10): money reaches the books only through the invoices and credit notes that people issue.
- No legal or tax opinion. A tax finding says "this line's tax category differs from the product's", never what tax is due.
- No checking of the supplier's own arithmetic beyond matching its charges to customers.
- No AI decision. Matching and rules are deterministic. A model may later propose a match for a person to confirm through AI Suggestions `[PR]`; that is an extension point here, not a work item.
- Importing the old tool's invoices as CrestApps invoices is not planned (question Q6). They are evidence rows.

## 2. What exists today

Verified by opening the files named, on 2026-12-28; nothing was built or run.

| Area | What it does | Where | Mark |
| --- | --- | --- | --- |
| Unbilled charges | `BillableItem` (a charge to bill later) and `IBillableSource`/`IBillingService` put unbilled work on draft invoices and mark it billed by a line, once | [BillableItem.cs](../../../src/Abstractions/CrestApps.OrchardCore.Invoicing.Abstractions/Models/BillableItem.cs), [IBillingService.cs](../../../src/Abstractions/CrestApps.OrchardCore.Invoicing.Abstractions/Services/IBillingService.cs), [BillingFeature.cs](../../../src/Modules/CrestApps.OrchardCore.Invoicing/Billing/BillingFeature.cs) | `[main]` |
| Billing review | One queue of all billable items with states Pending, Approved, NonBillable, Deferred, Posted; approve, adjust with a reason, defer, post to grouped drafts, reverse; automatic posting rules per source; page `Commerce > Billing review`; data set `BillingReviewItems` | `src/Abstractions/CrestApps.OrchardCore.Invoicing.Abstractions/Services/IBillingReviewService.cs`, `src/Core/CrestApps.OrchardCore.Invoicing.Core/Services/BillingReviewService.cs`, `src/Modules/CrestApps.OrchardCore.Invoicing/Billing/BillingReview*.cs` | `[PR]` |
| What billing review already finds | Work that became a `BillableItem` and is not on an invoice yet: approved billable time that no agreement covers, approved billable expenses with a customer, hand-entered charges. The KPI "Unbilled work" totals the approved ones by age. Milestones and overage never pass through it: Agreement Billing invoices them. A project with a milestone not invoiced can't close (`ProjectUnbilledCloseCheck`) | `TimeEntryPostingService.cs` (Time Approval), `ExpenseBilling.cs`, `ProjectMilestoneBilling.cs`, `PsaKpiReports.cs` | `[PR]` |
| What it cannot find | Anything that never became a billable item, and anything outside the site: time not submitted or approved, seats and devices beyond the contracted quantity, products with no contract line, prices and discounts, other systems' records. The PSA plan's "Next" list names two of these as capabilities without a work package: P-14 "Licence and consumption reconciliation" and PN-5 "True-up of counted quantities after a charge in advance" | section 27 of `docs/engineering/psa/psa-platform-plan.md` as changed by #1712 | `[stack]` |
| Contract lines beside today's count | Data set of recurring lines with the fixed quantity, the source and "Quantity today", read from the source when the report runs. No history, no billed quantity, no comparison | [AgreementRecurringLinesDataSet.cs](../../../src/Modules/CrestApps.OrchardCore.Agreements/Reports/AgreementRecurringLinesDataSet.cs) | `[main]` |
| Agreements | Recurring lines (`AgreementAddition`: product, fixed quantity or a quantity source, price, cost, frequency, advance or arrears, pro-rata, start, end), entitlements, amendments with before and after | [AgreementAddition.cs](../../../src/Abstractions/CrestApps.OrchardCore.Agreements.Abstractions/Models/AgreementAddition.cs), [IAgreementLifecycleService.cs](../../../src/Abstractions/CrestApps.OrchardCore.Agreements.Abstractions/Services/IAgreementLifecycleService.cs) | `[main]` |
| Agreement Billing | Bills recurring lines, overage of closed periods, milestones and top-ups, each once by key; keeps every charge with its quantity and service dates in `AgreementBillingRecord`; lists what it skipped or could not bill; **issues** agreement invoices by itself in both collection modes. A line is billed either by the day or whole; whole periods are priced on the terms of their first running day in advance and of their last in arrears, however few days they run. Periods are calendar months, quarters and years | [AgreementBillingRecord.cs](../../../src/Abstractions/CrestApps.OrchardCore.Agreements.Invoicing.Abstractions/Models/AgreementBillingRecord.cs), [AgreementBillingReader.cs](../../../src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementBillingReader.cs), [agreements-invoicing.md](../../../src/CrestApps.Docs/docs/modules/agreements-invoicing.md) | `[main]` |
| Terms by day | "The recurring lines an agreement had on each day", from its amendments | [AgreementTermsTimeline.cs](../../../src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementTermsTimeline.cs), an internal class of the module | `[main]` |
| Expected charges | `IAgreementBillingForecaster.ForecastAsync(agreement, until)` works out every recurring charge with taxes, for an agreement that needs not be saved, as if nothing was billed yet and with today's counts and tax rates | [IAgreementBillingForecaster.cs](../../../src/Abstractions/CrestApps.OrchardCore.Agreements.Invoicing.Abstractions/Services/IAgreementBillingForecaster.cs) | `[main]` |
| Counted quantities | `IAdditionQuantitySource.GetQuantityAsync(agreement, date)`: account contacts on `main`; assets and monitored devices in the PR. Read on the billing day and frozen for the period | [IAdditionQuantitySource.cs](../../../src/Abstractions/CrestApps.OrchardCore.Agreements.Abstractions/Services/IAdditionQuantitySource.cs), `RmmIntegrations.cs`, `AccountAssetsQuantitySource.cs` | `[main]`, two sources `[PR]` |
| Remote monitoring | Connections, organization to account mappings, devices synced to Assets, alerts; one provider | `src/Abstractions/CrestApps.OrchardCore.Integrations.Rmm.Abstractions`, `src/Core/CrestApps.OrchardCore.Integrations.Rmm.Core` | `[PR]` |
| Assets and licences | `Asset` with external keys and life cycle; `SoftwareLicense` with product, seats, expiry, account and installs | `src/Abstractions/CrestApps.OrchardCore.Assets.Abstractions/Models/SoftwareLicense.cs` (licences are `[PR]`; the Assets module is on `main`) | mixed |
| Time | Approval per period, rate snapshot, posting to billable items; a posting error is kept on the approval; data sets `TimeEntries` and `TimeApprovalCompliance` | `src/Modules/CrestApps.OrchardCore.TimeTracker.Approvals` | `[PR]` |
| Expenses | Reports with billable items; `ExpenseBiller` makes one billable item per approved billable expense with a customer | `src/Modules/CrestApps.OrchardCore.Expenses/Billing/ExpenseBilling.cs` | `[PR]` |
| Purchasing | Supplier price lists with dated costs, purchase orders, serials that become the customer's assets on delivery | `src/Core/CrestApps.OrchardCore.Inventory.Core/Models/SupplierPriceList.cs` | `[PR]` |
| Accounting sync | Sends invoices and credit notes out, brings payments in, keeps `AccountingMapping` (customer, item, tax code) | `src/Abstractions/CrestApps.OrchardCore.AccountingSync.Abstractions/Models/AccountingMapping.cs` | `[PR]` |
| File import | Content Transfer imports files into any `IContentTransferRecordImporter` with progress, resume and a file of failed rows, from its own file store. Importers are registered in code with fixed columns | [IContentTransferImportTarget.cs](../../../src/Abstractions/CrestApps.OrchardCore.ContentTransfer.Abstractions/IContentTransferImportTarget.cs), [ContentTransferFileStore.cs](../../../src/Core/CrestApps.OrchardCore.ContentTransfer.Core/Services/ContentTransferFileStore.cs) | `[main]` |
| Data connections | `IDataConnector` for HTTP APIs, SQL Server, media files and search indexes; an imported data set keeps the active and the previous version of its rows | [ConnectedDataSet.cs](../../../src/Abstractions/CrestApps.OrchardCore.DataConnectors.Abstractions/Models/ConnectedDataSet.cs), [IDataConnector.cs](../../../src/Abstractions/CrestApps.OrchardCore.DataConnectors.Abstractions/IDataConnector.cs) | `[main]` |
| Data pipelines | Orchard Core data pipelines read a file or a connected data set and reshape its columns, and a module adds a destination step that saves rows and returns the refused ones with a reason, as Payroll's **Save pay inputs** does. The PSA migration page tells firms to load old invoices and time entries with a pipeline of their own | [SavePayInputsStep.cs](../../../src/Modules/CrestApps.OrchardCore.Payroll/DataPipelines/SavePayInputsStep.cs), [payroll-pay-runs.md](../../../src/CrestApps.Docs/docs/user-manual/finance/payroll-pay-runs.md) | `[main]`, the migration page `[PR]` |
| Migration toolkit | Import templates for accounts, contacts, assets, agreements with entitlements, open tickets and rate cards. Its page says time entries, invoices and closed tickets are not part of it, and that entitlements start full on the go-live date | `src/CrestApps.Docs/docs/modules/psa-migration.md`, `AgreementsImportTarget.cs`, `src/Modules/CrestApps.OrchardCore.Psa/wwwroot/migration` | `[PR]` |
| Insight cards | Nightly deterministic signals with a fingerprint: a dismissed card opens again only when its signal changes | `src/Modules/CrestApps.OrchardCore.Psa.Analytics/Insights`; package WP-21a would make it a block of its own | `[PR]`, `[stack]` |
| Golden fixtures | Agreements balances, coverage and profitability; with the PR also month-end billing (3 accounts, 5 agreements, 400 entries, 7 invoices), rates, time and KPIs, written by an independent author and checksummed | [tests/fixtures/psa/agreements](../../../tests/fixtures/psa/agreements/README.md); `tests/fixtures/psa/billing/month-end` | `[main]` part, `[PR]` rest |
| Reference data | `PsaReferenceDataGenerator`: 2,000 accounts, 2,000,000 time entries, seeded; page budgets and load tests | `docs/engineering/psa/budgets.md` | `[PR]` |

**Conclusion on overlap.** Billing review answers "which billable items are not on an invoice". The audit answers "what should have become a billable item, a contract line or an invoice line, and did not". It never lists a pending billable item as lost money; it links to the queue. Its only findings about items inside the queue are about age and about work written off (rules R10 and R11).

## 3. Gaps

| # | Gap | Evidence |
| --- | --- | --- |
| G1 | No neutral record of what was delivered, contracted and billed, so records of two systems can't be compared | No such type in `src/Abstractions` on either branch; each block has its own records |
| G2 | No history of counted things ("Quantity today" is all a report can show). A monitored device keeps `Active`, `SyncedUtc` and `LastContactUtc` and is overwritten by each sync; an imported data set keeps two versions; the device and asset quantity sources ignore the `date` they are given and count now | `RmmConnection.cs`, `DefaultRmmSyncService.cs`, `RmmIntegrations.cs`, `AccountAssetsQuantitySource.cs` `[PR]`; `ConnectedDataSet.cs` `[main]` |
| G3 | External identities are kept per consumer (`RmmAccountMapping`, `AccountingMapping`, `AssetExternalKey`), each confirmed separately, without a confidence, a reason or a "not the same" answer. A fourth copy would break the reuse ladder | the three types `[PR]`; `docs/engineering/building-blocks.md`, section 1 |
| G4 | No name or product matching with an explanation. No similarity code exists outside AI search packages | search for the usual algorithm names over `src` |
| G5 | A quantity source gets the agreement and the day but not the line, so one source can't return seats of product A for one line and of product B for another | `AgreementAdditionCalculator.ReadQuantityAsync` in [AgreementAdditions.cs](../../../src/Core/CrestApps.OrchardCore.Agreements.Core/Services/AgreementAdditions.cs) `[main]` |
| G6 | The dated terms of an agreement are readable only inside Agreement Billing | `AgreementTermsTimeline` is `internal` `[main]` |
| G7 | A billable item has one `Date` and no service period; a line billed from it gets that day as start and end. (The PR's building blocks catalog names `PeriodStart` and `PeriodEnd`; the class at 22254a304 does not have them) | `BillableItem.cs`, `BillingServices.cs` `[PR]` |
| G8 | Every registered billable source can be chosen in an automatic posting rule. A source whose items must always be reviewed by a person can't say so | `BillableItemSource`, `BillingPostingRule` `[PR]` |
| G9 | Import targets have fixed columns. An export of another tool has its own column names, signs and date formats. A data pipeline can reshape one, but somebody has to design the pipeline (Q12) | `IContentTransferRecordImporter`, `DefaultContentTransferImportTargetResolver` `[main]` |
| G10 | Contracts with recurring lines can't be imported from a file: the agreements template has entitlements and an overage rate, and no recurring line. Used hours can't be brought over | `AgreementsImportTarget.cs`, `psa-migration.md` `[PR]` |
| G11 | No check that a firm's past invoices and what CrestApps would bill are the same | none found; the toolkit has no comparison |
| G12 | No place to record "this difference is agreed" (free seats, own-licence customer, goodwill) that later runs respect | none found |
| G13 | `InvoiceQuery` has no issue-date range, so a reader of one month's invoices for one customer pages through all of them | [InvoiceQuery.cs](../../../src/Abstractions/CrestApps.OrchardCore.Invoicing.Abstractions/Services/InvoiceQuery.cs); `InvoiceIndex.IssuedUtc` exists `[main]` |
| G14 | Nothing public tells what Agreement Billing will still bill for a running period once an agreement is changed. The forecaster starts from an empty billing record, and the reader that knows what was billed is internal | [AgreementBillingForecaster.cs](../../../src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementBillingForecaster.cs), [AgreementBillingReader.cs](../../../src/Modules/CrestApps.OrchardCore.Agreements.Invoicing/Services/AgreementBillingReader.cs) `[main]` |
| G15 | Agreement lines follow calendar periods. A contract billed from the 15th, or yearly from its anniversary, can't be billed the same way after a switch | `EntitlementCalculator.CalendarPeriodOf` in [EntitlementCalculator.cs](../../../src/Core/CrestApps.OrchardCore.Agreements.Core/Services/EntitlementCalculator.cs) `[main]` |

## 4. Definition of complete

Who runs each check: **B** builders' tests in CI, **S** the sealed runner (S4), **P** a person.

| # | Criterion | Run by |
| --- | --- | --- |
| A1 | **Ready findings are right.** On a sealed final set, with at least 500 finding groups marked Ready (counted as section 7.2 says), at most 8 are false alarms, and at most 3 of them in one firm. 8 in 500 puts the one-sided 95% upper limit of the rate at 2.9 per 100 (exact binomial) | S |
| A2 | **Check findings are worth reading.** On at least 300 finding groups marked Check, at most 21 are false alarms (upper limit 9.9 per 100, same method) | S |
| A3 | **Leaks are found.** Of at least 900 planted leaks that the given files can show, at least 95% (lower limit 93.6%) and at least 98% of their amount per currency appear as a finding of the right kind and customer. Every rule has at least 40 leaks, and at least 36 of 40 are found, so that no rule can fail unseen. At least 80% of the leaks whose evidence the author calls complete are marked Ready, so that calling everything Check doesn't pass. Leaks the files can't show are listed by the author beforehand and scored apart | S |
| A4 | **Look-alikes are left alone.** Of 300 look-alikes, 25 for each family of section 5.6, at most 8 become a finding of either tier (upper limit 4.8 per 100), and at most 2 of any one family. Two more firms that bill correctly (50 customers, 12 months, look-alikes and no leaks) give at most 3 Ready finding groups together | S |
| A5 | **Amounts are exact.** For every Ready finding that is right, the amount equals the author's to the minor unit of its currency, and no total adds two currencies | S, B |
| A6 | **Both directions.** At least 150 of the 900 leaks are duplicates or over-billing. At least 143 of 150 are found, their false alarms count in A1 and are also reported apart, and the summary shows money owed to customers with the same prominence as money owed by them | S, P |
| A7 | **Nothing is posted.** A test runs every fix kind, every rule and every scheduled job on a full site, with automatic posting rules on and automatic collection on, and then finds no issued invoice, issued credit note, ledger transaction or payment attempt that an audit step made. The one follow-on effect is tested and shown before approval: once a person approves a contract change, Agreement Billing bills the days from then on by its own rules | B |
| A8 | **Nothing is billed twice.** With the same finding fixed twice, two people fixing at once, a hand-made invoice between audit and fix, and a crash after each write, the customer is billed for each unit and day at most once. Checked on SQLite, PostgreSQL and SQL Server (S1) | B |
| A9 | **Never silent on missing data.** If a file lacks a month, a customer or its control total, the run says which comparison it could not make and makes no "never billed" finding from the absence | B, S |
| A10 | **Dismissals hold.** A dismissed finding or standing exception stays quiet while its facts are unchanged, and only the amount beyond the exception comes back | B, S |
| A11 | **Standalone.** On a tenant with only the audit, Content Transfer and what they depend on (no Agreements, Invoicing, Tickets or Time Tracker feature on), a firm goes from five files to findings and an export of charges, in a browser journey | B |
| A12 | **In-house.** On a tenant from the PSA recipe, the month of the month-end golden data, billed by the product and extended with counted things, deliveries and supplier costs that agree with it, gives zero findings; with 12 planted leaks it gives those 12 | B |
| A13 | **To the cent.** The switch check reports each customer and month as Same, Explained or Different; on the sealed switching firm every line that should match does with a net difference of 0.00, and every planted difference is reported with its cause. Tax is compared apart, because the forecast uses the tax rates of the day it runs | S |
| A14 | **Scale.** 2,000 customers, 200,000 counted things and 24 months of evidence: a full month's run finishes within 15 minutes on PostgreSQL and SQL Server, within 1 GB of managed memory, and the finding list answers within 800 ms p95, the PSA's budget for an admin list page (`docs/engineering/psa/budgets.md` `[PR]`). The result names the machine and database | B |
| A15 | **Private.** A person limited to their own accounts sees no finding, evidence row, name, count or total of another account on any page, data set, export, API or AI tool; a second tenant sees nothing. One isolation probe per way in | B |
| A16 | **Real money.** One firm's real month: a person who knows the answers first lists the leaks they know of, then judges every finding. False alarms, missed leaks and their exact 95% limits are recorded, with the amount later invoiced and paid. No pass mark: one month is too small for one | P |

**Why 3 and 10 per 100.** A Ready finding is one a person may turn into a charge after reading one page. At 3 in 100, about one wrong charge per 33 reaches billing review, where a second person still sees it before a customer does. A Check finding asks a question, so more of them may be wrong. Both limits are a judgement, not a measured industry figure.

**What the numbers can and can't say**

- *Aim well below the limit.* A product that is truly wrong 1 time in 100 passes A1 93% of the time; one at 2 in 100 passes only 33%. For A2 the same is 95% at 5 in 100 and 56% at 7 in 100.
- *Findings of one firm are not independent.* One wrong mapping or one odd contract makes several false alarms together, so the binomial limit is optimistic. That is why the unit is a group, why A1 has a limit per firm, why the set has 12 firms, and why the report also gives the rate per firm.
- *The rate depends on the mix.* Few leaks among many correct look-alikes give a worse rate with the same product. The mix (900 leaks, 300 look-alikes, two clean firms) is fixed in 06-P0-3 before the engine exists and is printed beside the result.
- *A second try is weaker.* A product at exactly the limit passes one try in 20, and about one in ten if it gets two. The number of tries is reported, and a third needs new firms and a new decision.
- *Proving 1 per 100* would take at least 299 Ready groups without one false alarm, and about 1,050 with at most 5 for a product at 0.3 per 100 to pass nine times in ten. More made-up firms could supply that, but how closely they resemble real ones is then the larger error, so the effort goes to A16 instead.

A synthetic score never stands for A16. Made-up firms find bugs; they do not show how a real firm's data looks.

## 5. Design and where the code goes

### 5.1 Owners and the reuse ladder

| Concept | Owner and step | New code |
| --- | --- | --- |
| Evidence, matching suggestions, rules, findings, exceptions, audit runs | New building block **Billing audit** (step 4: no block owns it; two consumers from the start, the PSA and a standalone firm) | `src/Abstractions/CrestApps.OrchardCore.BillingAudit.Abstractions`, `src/Core/CrestApps.OrchardCore.BillingAudit.Core`, `src/Modules/CrestApps.OrchardCore.BillingAudit` |
| Which record of an outside system is which record here | Extracted (step 4): `ExternalRecordMapping`, contracts beside `RecordRef` in `CrestApps.OrchardCore.Abstractions/Records`, store in `CrestApps.OrchardCore.YesSql.Core`, table with Resources, as record links are `[PR]`. Project 05's Import Ledger holds the same key for another purpose (section 5.5, Q10) | 06-P2-4, 06-P4-8 |
| Terms of an agreement by day; quantity per line; recurring lines and opening usage from a file | Agreements (step 3) | 06-P4-1, 06-P6-2, 06-P7-1, 06-P7-2 |
| What a changed agreement will still be billed; the first day billed, from a file | Agreement Billing (step 3) | 06-P5-8, 06-P7-5 |
| Service period and "always reviewed" on a billable item; invoices by issue date | Invoicing (step 3) | 06-P5-1, 06-P4-3 |
| Import targets made from saved settings; saved column profiles (which column is which field, date and number format, sign) | Content Transfer (step 3). Project 10 plans the same for bank files | 06-P2-3, 06-P2-7 |
| Charging, crediting, approving, amending, reminding, reporting, exporting | Invoicing, Agreements, Approvals, Follow-ups, Reports (step 1 and 2) | integrations only |

The integrations with Agreements, Invoicing, Time Tracker, Expenses, Assets, monitoring and Inventory are `[RequireFeatures]` startups in the BillingAudit module: the audit is their consumer, and none of them learns about it. The block is not named `Psa*`, because no project outside the PSA modules may reference those (`PsaReferenceGuardTests` `[PR]`), and a firm without the PSA uses it.

**Relation to P-14 and PN-5** `[stack]`. The PSA plan's "Next" section puts a licence quantity source in an integration block, a variance data set in Agreement Billing, and an optional true-up line in Agreement Billing. This plan keeps the first (06-P6-2 supplies it from evidence), replaces the variance data set by the audit's findings (one place that compares, question Q2), and leaves the true-up line to Agreement Billing: the audit can show that a count grew, and Agreement Billing would bill the growth as a rule.

### 5.2 Features

| Feature ID | Depends on | Adds |
| --- | --- | --- |
| `CrestApps.OrchardCore.BillingAudit` | Accounts, Reports, Resources, Timeline | Evidence, mappings, rules, findings, exceptions, export of charges. With Content Transfer on: file intake; with Follow-ups on: exception reminders |
| `CrestApps.OrchardCore.BillingAudit.Fixes` | BillingAudit, Invoicing Billing, Approvals | Prepared corrections: billable item, agreement change, draft credit note |
| `CrestApps.OrchardCore.BillingAudit.Connections` | BillingAudit, Data Connectors | Intake from connected data sets |
| `CrestApps.OrchardCore.BillingAudit.Switching` | BillingAudit, Agreement Billing | The switch check |

`[PR]` items the module needs at run time only when present: billing review, Time Approval, Expenses, monitoring, software licences, supplier prices.

### 5.3 Evidence

One neutral row for all sides, with no reference to a PSA type:

```
EvidenceRow
  Side        Delivered | Contracted | Billed | Cost
  Measure     Count | Hours | Amount            (open string; "Count" covers seats, devices, licences)
  Customer    ExternalKey                       (the source's own customer id and name)
  Item        ExternalKey                       (product code, plan, device class, work type)
  Subject?    ExternalKey                       (one device or person, when the source names it)
  Quantity, Unit, UnitPrice?, DiscountPercent?, Amount?, Currency?, TaxCategory?
  From, To                                      (whole days, both included, in the source's time zone)
  Reference?  document number and line          (invoice INV-1 line 3, time entry 88)
  Attributes  small string map                  (status, term, commitment end, cadence, period anchor, billed from)
```

- **Days, not instants.** Rows hold pure dates. Exports with an exclusive period end (the FOCUS cost and usage specification describes `ChargePeriodEnd` so) are converted by the import profile. The time zone belongs to the source; comparisons use the agreement's time zone, else the site's.
- **Intakes.** Rows arrive in an `EvidenceIntake`: source, side, the months and customers it claims to cover, whether it is **complete** for them, control totals (row count, quantity or amount typed from the source's own screen), the file's hash, who added it, and when. Absence is evidence only inside a complete intake whose control total agrees. This one rule prevents the most damaging false alarm: "never billed", because a page of the invoice export was missing.
- **History.** Counted things are kept as spans: a device seen on 1, 2 and 3 March is one row from 1 to 3 March, extended by the next intake. A thing missing from a complete intake ends the day before; a thing missing from an incomplete one stays open and is marked stale. So "how many on 14 March" is answered later, which the current records can't do (G2).
- **Storage.** `EvidencePage` documents in a `BillingAudit` YesSql collection, one per source, external customer, side and calendar month, split at 2,000 rows, with `EvidencePageIndex(SourceId, CustomerKey, Side, Month, Part)`. A run reads one customer at a time; replacing or erasing a customer's month replaces its pages. Rejected: one document per row (200,000 counted things a month make the run spend its time on documents), and the data connectors' row store (it keeps two versions and is keyed by data set, not by customer).
- **Late facts.** A later intake for the same month replaces its pages, and the finding keeps a copy of the rows it was based on, so what a person saw when deciding can always be shown.

### 5.4 Items and counting

- **`AuditItem`**: what the firm sells as one thing, such as "Workstation support". It names an optional product, a measure, a `CountRule` and which external items count toward it with which factor (one bundle code can count as one security licence and one mail seat). It is only a comparison group: it has no price and is never sold, so it does not repeat Products.
- **`CountRule`**: `OnBillingDay` (default; the way quantity sources are read today), `Average`, `Peak`, `AnyTime`, with an optional grace (days a removed device still may be listed, days a new one is free) and filters on attributes (skip devices with no contact for 30 days, skip accounts of kind shared mailbox).

### 5.5 Matching

- **`ExternalRecordMapping`** `{ Source, Kind, ExternalId, ExternalName, Target: RecordRef, State, Reasons[], DecidedBy, DecidedUtc }` with states Suggested, Confirmed and Refused. Kinds in use: customer to a party, item to an `AuditItem`, device to an asset, person to a contact.
- **Existing answers count.** An `IExternalRecordMappingSource` lets the monitoring and accounting mappings and asset external keys answer first, so a customer mapped there is not asked again. Moving those records onto the shared type is question Q3. Project 05 plans an Import Ledger in Content Transfer: which outside record an import *created*. This record says which existing records a person *decided* are the same. Both answer "what is this outside ID here", so the ledger registers as a source and nobody confirms again what an import made; Q10 asks whether they should be one record.
- **Suggestions** come from a pure scorer: exact keys (tax number, external key, verified e-mail domain, serial with maker, product code), then names after normalization (legal forms, punctuation, case, accents, word order). Candidates are found by shared rare words and keys, never by comparing all with all. Each suggestion keeps its reasons in words: "same e-mail domain contoso.example", "same name without 'Ltd.'".
- **Only strong keys confirm by themselves**, and only when exactly one candidate has them and no fact contradicts (another country, another maker). A name alone never does, however similar. When the best two candidates are close, both are shown and neither is preselected.
- **A Ready finding needs confirmed mappings on every side it uses.** Rows without one go to the mapping list with the amount they hold back, largest first. They are not findings. This is the main lever for A1, and the reason the first run of a firm shows a mapping list before it shows money.
- **Learned** means remembered: a confirmed or refused pair is reused for that source, and a refused pair is never suggested again. Nothing is learned across tenants.

### 5.6 Rules

`IBillingAuditRule { Code; Sides needed; Evaluate(comparison) }`, registered with `AddBillingAuditRule<T>()`. The engine first builds one comparison per customer, item and billing period (a calendar period, or one anchored on the contract's own day) from the rows, with the days on which anything changes, and hands it to each rule. A rule is pure and returns claims; it reads no store.

| Rule | Finds | Amount |
| --- | --- | --- |
| R01 Too few billed | Delivered count above billed count, for a contract line that is billed by count | Missing units × the contract's price for the period |
| R02 Never billed | A delivered item with no contract line and no billed line | None when no price is known: a Check finding |
| R03 Contract line not invoiced | A contracted line whose period is due and has no billed line. In-house it also reads what Agreement Billing skipped or could not bill | The line's amount |
| R04 Started late or stopped early | Billing covers fewer days than the contract line | The missing days by the line's pro-rata rule |
| R05 Discount past its end | A discount still given after its last day | Discount given after that day |
| R06 Price below the contract | Billed price under the contract's price of that day, a missed renewal uplift included | Difference × quantity |
| R07 Cost rise not passed on | Supplier cost per unit rose and the price did not, or the margin is below the item's floor | Shown as margin lost, never as a claim on the customer: Check |
| R08 Delivered after the contract ended | Delivery or time on days after an agreement expired, was suspended or cancelled | Last price × units, Check |
| R09 Product delivered, not billed | A delivered serial or product for a customer with no billed line | Price on file, else none |
| R10 Time or expense stuck | Billable work older than N days that is not submitted, approved, posted or has no customer; an item deferred past its day | Value at its rate; links to the page that unblocks it |
| R11 Written off | Work marked non-billable or adjusted down with no reason, or above a limit per customer and month | Value written off, Check |
| R12 Overage not billed | A closed period over its allowance with no overage charge | Hours over × rate, Check when no rate is agreed |
| R13 Part-month wrong | The billed part of a first or last period differs from the line's own pro-rata rule | Difference |
| R14 Tax category differs | A billed line's tax category differs from the product's or from the same line last month | None: Check |
| R15 Billed twice | Two billed lines for the same customer, item, contract line and days | The second amount, owed to the customer |
| R16 Too many billed | Billed count above both the delivered and the contracted count, minimums considered | Extra units × price, owed to the customer |
| R17 Billed after it ended | Billing continues after delivery and contract both ended | The amount after the end, owed to the customer |
| R18 Paid for by nobody | A supplier charge that maps to no customer | The cost |

**Look-alikes.** An `IBillingAuditExplanation` (registered with `AddBillingAuditExplanation<T>()`) may explain all or part of a claim. A fully explained claim makes no finding; a partly explained one keeps the rest, and the finding lists what was subtracted. The families, each with its own tests:

1. Included or free quantity, minimum quantity, and seats inside a flat fee or a bundle.
2. Quantity counted on the billing day and frozen by contract, so growth later in the period is not owed.
3. Billed in advance, in arrears, quarterly or yearly, on another month's invoice, or not due yet.
4. Billed to a parent company, another payer, or through another item code or a summed line.
5. Part-month by the contract's rule, including a line billed whole by design.
6. Credit note, replaced or voided invoice, goodwill, warranty work, rework.
7. Covered hours, retainer, unlimited support, fixed-price project, non-billable stage, a ticket marked no charge.
8. Trial, internal use, not-for-resale and the firm's own devices; the customer's own licence.
9. Supplier cancellation or grace period, yearly commitment, a seat returned to the pool.
10. The same machine listed twice after a new installation, a retired device still listed, a device moved between customers in the month, shared mailboxes and service accounts.
11. Rounding, currency, tax-inclusive prices, dates across a time zone.
12. Billing that began on a chosen later day (`BillFrom`), with earlier periods left out on purpose.

**Ready or Check.** Ready means: every mapping confirmed, every intake it used complete with an agreeing control total, a price known from the contract or an issued invoice, and nothing left unexplained that a family above could explain with data the firm has not given. Anything else is Check. An amount on a Check finding is shown as an estimate and left out of the Ready totals, and no fix is prepared from it until a person settles the missing fact on its page, which the history keeps. There is no numeric "confidence" on a finding; the page says what is missing.

### 5.7 Findings

`AuditFinding { Id, Rule, Customer, Item, PeriodStart, PeriodEnd, Direction(OwedByCustomer, OwedToCustomer, OwnCost), Tier, Quantity, Amount?, Currency, Lines[] (the arithmetic), Evidence[] (copies), Explained[], Fingerprint, State, OwnerId, FixRef?, History }`.

- The ID is made from rule, customer, item, contract line and period, so a second run updates the finding. The fingerprint is computed from quantity, price and dates.
- States on a `TransitionTable`: Open, Dismissed, FixPrepared, Invoiced, Paid, Cleared. Cleared means the facts no longer show it. A fix that is voided, deleted or credited goes back to Open; one a reviewer marks non-billable in billing review becomes Dismissed with the reviewer's reason. For a credit, Invoiced means the credit note was issued, and it is the last state.
- A finding is per billing period, so a leak of six months is six findings, listed as one group with one fix.
- **Dismissal** takes a reason (agreed with the customer, own mistake in data, goodwill, too small, other with text) and either this finding only or a standing `AuditException { Customer, Item, Rule?, Quantity or Amount allowed, From, To?, Reason, ApprovedBy }`. An exception is a cap with an end date, not a mute: five free seats explain five, and the sixth is a finding. It is offered for review 30 days before it ends, through Follow-ups.
- One audit finding per problem: when two rules claim the same units and days, the more specific one wins (order in the engine, tested), so an amount is never counted twice in a total.

### 5.8 Corrections

`IAuditFixProvider { Kind; CanPrepare(finding); PreviewAsync; PrepareAsync }`, registered with `AddAuditFixProvider<T>()`. Prepare runs under a lock on the customer, evaluates the finding again on current data, and refuses when it changed. The person needs the audit's permission and the owner's own permission for that action.

| Fix | What it does | What stays with a person |
| --- | --- | --- |
| One-off charge | A `BillableItem` with source type `BillingAudit`, the finding group as `SourceId`, a stable ID made from the findings it covers, the service period, state Pending | Approve and post in billing review, then issue |
| Contract change from today | An approval request of type `BillingAuditAgreementChange` that shows the agreement before and after and what it will bill; on approval, `IAgreementAmendmentService.AmendAsync` with the day of approval, and the one-off charge for the days before, in the same step | The approval, by someone who may also make that change and, where Agreement Billing asks for it, issue invoices. A change the customer must sign goes to a proposal instead |
| Credit | `ICreditNoteCommandService.CreateDraftAsync` for the invoice line and amount | Issue the credit note |
| Unblock | No new record: opens the time approval, the expense report or the billing item | The work there |
| Charge outside | A row in a "charges to add" CSV for the firm's own invoicing tool | Entering it there |

**Decision: the past goes through billing review, the future through the agreement.** Agreement Billing issues agreement invoices by itself and charges them in automatic collection, and it bills the days of an amendment dated in the past `[main]`. So a correction never dates an amendment before the day it is approved. Past days become the one-off charge. Where the past ends depends on what Agreement Billing will still bill, which its own code decides:

| The line | One-off charge ends | Agreement Billing bills |
| --- | --- | --- |
| By the day, fixed quantity | The day before the amendment | From the amendment on, also inside a period billed already |
| By the day, counted by a source, running period billed | The end of the running period: its count is frozen | The next period, with the new count |
| Whole, in advance, on the agreement before this period | The end of the running period, billed yet or not: it is priced on its first day's terms | The next period |
| Whole, in arrears | The end of the last closed period | The whole running period on the new terms, at its end |
| A new line, whole | The end of the last closed period | The whole running period, however few days are left. Starting the line next period instead moves the running one to the charge |

The table explains the cases; the code doesn't repeat it. 06-P5-8 makes Agreement Billing answer "what will you still bill for this period after this change", and the charge is what was owed less what was billed and less that answer. Both parts are computed again when the request is approved, because the days between asking and approving would otherwise fall between them. The preview shows both parts and the sum. A one-off for part of a period is one unit at its amount, as Agreement Billing writes its own, because quantity times a rounded price can miss a cent. Rejected: one back-dated amendment (shorter, but it would issue, and in automatic collection charge, without a review), and adding both for the same days (bills twice).

**Closing the loop.** `IInvoiceObserver` (which also hears issued credit notes) and `IBillingReviewObserver` `[PR]` follow the line that carries the billable item: issued makes the finding Invoiced, settled makes it Paid, and void, delete, take off or full credit open it again. A part-paid invoice stays Invoiced; reports show the invoice's paid share separately and do not guess which line it paid. For a standalone firm the next billed intake closes it: a billed row with the reference printed in the CSV, or the same customer, item, period and amount confirmed by a person.

### 5.9 Access and privacy

- Permissions: `ViewBillingAudit`; `ViewAccountBillingAudit` (only the accounts the person looks after, by `IAccountScopeService`); `ViewBillingAuditCosts` (supplier cost and margin); `DecideBillingAuditFindings`; `PrepareBillingAuditFixes`; `PrepareOldBillingAuditFixes` (older than the look-back limit, Q7); `ManageBillingAudit` (sources, profiles, mappings, exceptions, runs). One `IBillingAuditAccessService` gives the scope; every page, data set, export, API, search and AI tool uses it. Rows whose customer is not mapped are visible only with `ViewBillingAudit`.
- Uploads go through Content Transfer's own store and are deleted when the intake is accepted or refused. Client exports don't go in the media library, whose files are meant to be served.
- Names and e-mail addresses of customers' employees are needed only to match a person. A source can be set to counts only, and then rows are summed before they are stored. Otherwise the person's key is stored as a keyed hash with a masked hint, and an `IPersonalDataContributor` answers export and erasure.
- Evidence is kept for a set number of months (default 25, so two contract years can be compared), then deleted by a job. Findings keep their copies until the finding itself is deleted.
- One tenant per firm (the PSA's D-05 `[PR]`). There is no cross-tenant benchmark, shared mapping list or telemetry with names, amounts or codes.

### 5.10 Standalone and in-house are the same flow

Sources differ, the engine does not. In-house sources produce the same `EvidenceRow`s through `IEvidenceSource.ReadAsync(scope, month)`; records with their own history (agreements, invoices, time) are read when the audit runs and are not copied, and records without it (devices, assets, licences, contacts) are recorded each day by one job. A firm can start with files and replace them source by source.

## 6. Work

**Entry condition of every phase: PR #1558 is merged into `main`.** The maintainer said "after", so nothing below starts before it without a new decision.

**Merged is not finished.** The improvement plan of #1705 recommends merging #1558 after its first step and doing the other steps before the first release, so records this plan reads may still change after the merge. 06-P0-1 records for each row below whether the packages are merged; an item waits for them, or goes ahead by a decision written in 06-P0-2.

| Seam | Packages planned on it | Items that wait |
| --- | --- | --- |
| Billing review and unbilled charges | WP-02a, WP-11 | 06-P4-3, 06-P5-1, 06-P5-2 |
| Time and expense posting, charge target | WP-10a, WP-20a, WP-20b, WP-26 | 06-P4-5, 06-P5-2 |
| Assets and licences | WP-34, WP-13b | 06-P4-4, 06-P4-8 |
| Monitoring | WP-16a, WP-16b | 06-P4-4, 06-P4-8, 06-P6-5 |
| Inventory contracts | WP-17 | 06-P4-6 |
| Insight cards, record scope filter | WP-21a, WP-29a | None; use them when they are there |

P1 to P3 need none of these, which is one reason they come first.

What could start earlier if the maintainer asks, because it touches no PSA type:

| Could start | Why it is safe | Risk of doing it early |
| --- | --- | --- |
| Phase P1 (pure engine) | Neutral types, no store, no module | Rules written against contract terms that later packages rename; small |
| 06-P0-3 and the made-up firms of 06-P0-4 and 06-P0-5 | Only file formats and made-up data | None found |
| 06-P2-3 and 06-P2-7 (Content Transfer) | The seam is on `main` | Adds review load while #1558 is open |

Default: none of them starts early. Every phase also needs the exit check of the phase named in its entry line. Sizes: S up to about 500 changed lines, M up to about 1,500, L up to about 3,000, tests included.

### P0. Re-check after the merge, decide, and set the sealed work going

Goal: this plan matches the merged code. Entry: #1558 merged.

- [ ] **06-P0-1 Re-check every `[PR]` and `[stack]` fact** (size S; needs #1558 merged)
  - Build: update sections 2, 3 and 5 of this file against `main`. Go through this list: `BillableItem` fields and review states, `BillableItemSource`, `IBillingReviewService`; WP-02a and WP-11 (billing review and approvals); WP-10a (one billable rule), WP-20a and WP-20b (time billing as a feature; `PostedBillableItemId` leaves the entry), WP-26 (one charge target), WP-13b (licence installs become record links), WP-16a and WP-16b (monitoring without Tickets; the provider in its own module), WP-17 (`Inventory.Abstractions`), WP-21a (Insights block), WP-29a (record scope filter), WP-34 (assets); section 27 of the PSA plan (P-14, P-17, PN-5) from #1712; `SoftwareLicense`, `RmmDevice`, `AccountingMapping`, `SupplierPriceList`; the migration templates; whether background work is jobs (#1706); issue #1725's proposed Invoicing seams.
  - Checks: a script opens every path and searches every type name in this file and reports none missing; each `[PR]` mark becomes `[main]` or the text changes; items whose design changed are listed in the pull request.
- [ ] **06-P0-2 Record the decisions of section 11 and reserve the owners** (size S; needs 06-P0-1)
  - Build: the maintainer's answers in section 11; rows for Billing audit and external record mappings in [building-blocks.md](../building-blocks.md), marked planned; P-14 in the PSA plan points here.
  - Checks: no concept has two owners in the catalog; docs check passes.
- [ ] **06-P0-3 File formats, the scoring contract and the mix** (size S; needs 06-P0-2)
  - Build: `docs/engineering/big-bets/06-evidence-formats.md`: the four CSV layouts (delivered, contracted, billed, cost) with units, signs, dates, control totals and one worked example each; the shape of an answer file (leaks, look-alikes, what the files can't show, exact amounts); how A1 to A6 are counted, ties and partial finds included; and the mix of the sets (leaks per rule, look-alikes per family, clean firms), fixed here and not changed after the first score.
  - Checks: a reviewer who has not read section 5 computes the worked examples by hand and gets the stated amounts.
- [ ] **06-P0-4 Order the sealed firms** (size S; needs 06-P0-3)
  - Build: a request to the S4 owner for the sets of section 7.2 and for a scorer written from 06-P0-3 alone, naming the separate authors. No firm data is committed.
  - Checks: the request names author, content, size and due phase of every set; someone other than the builders accepts it.
- [ ] **06-P0-5 An open practice firm** (size M; needs 06-P0-3)
  - Build: one firm of 20 customers and 6 months for builders in `tests/fixtures/billing-audit/open-firm`, with leaks for every rule and look-alikes of every family, written by an agent that builds nothing here; a README of how values were obtained and a checksum manifest, as `tests/fixtures/psa` does.
  - Checks: the manifest test passes; two independent programs give the same expected findings.

Exit: every P0 item merged; sealed authors have started.

### P1. The engine, pure and neutral

Goal: rows in, findings out, with no database. Entry: P0 exit.

- [ ] **06-P1-1 Projects and the evidence model** (size M; needs 06-P0-3)
  - Build: the Abstractions and Core projects in the solution; `EvidenceRow`, `ExternalKey`, `EvidenceIntake`, `EvidenceCoverage`, `AuditItem`, `CountRule`, `AuditPeriod`; validation (dates in order, a currency with every amount, known sides); the test folder `tests/CrestApps.OrchardCore.Tests/BillingAudit`.
  - Checks: layering tests pass with no PSA, Agreements or Invoicing reference in Abstractions; a row with an amount and no currency is refused; public API baseline added.
- [ ] **06-P1-2 Spans, counting and comparisons** (size M; needs 06-P1-1)
  - Build: `EvidenceSpans` (merge sightings, end on a complete intake, stale on an incomplete one), `QuantityByDay`, the four count rules with grace and filters, `ComparisonBuilder` (customer × item × period, split at each change), with periods from a contracted row: monthly, quarterly or yearly, on the calendar or from an anchor day.
  - Checks: table tests for a device added on the 14th under each count rule in a 28, 30 and 31 day month; a missing day inside a complete series; February 29; a yearly period anchored on 15 March and a monthly one anchored on the 31st; property: the order and batching of intakes never change the spans.
- [ ] **06-P1-3 Explained matching** (size M; needs 06-P1-1)
  - Build: `NameNormalizer`, `MatchCandidateFinder` (keys and rare words), `MatchScorer` with reasons, `MatchDecision` (single strong key confirms; close seconds never do). Culture-invariant; no network, no model.
  - Checks: 60 hand-written pairs, half of them different companies with near names ("Northwind Dental" and "Northwind Dental Group" in two countries) of which none is confirmed; symmetric; renaming one side to the other's exact name never lowers a score; for 20,000 × 5,000 names the test asserts the number of candidates compared, so an all-pairs loop fails it; a benchmark reports the time.
- [ ] **06-P1-4 Rule contract and count rules R01 to R04** (size M; needs 06-P1-2)
  - Build: `IBillingAuditRule`, `AuditClaim`, `BillingAuditEngine`, precedence between rules, R01 to R04, tiers.
  - Checks: the arithmetic of each rule against hand values with 0, 2 and 3 decimal currencies through [CurrencyScale](../../../src/Abstractions/CrestApps.OrchardCore.Abstractions/Currencies/CurrencyScale.cs); a missing or incomplete billed intake gives a "could not compare" note and no claim (A9); two rules on the same units give one claim.
- [ ] **06-P1-5 Price, discount, cost and part-month rules R05 to R07, R13 and R14** (size M; needs 06-P1-4)
  - Build: the five rules; dated prices with uplift; pro-rata by the formula Agreement Billing documents (parts of a period add up to the whole).
  - Checks: parts of a period sum to the whole for 1,000 random splits; R07 never has direction OwedByCustomer; R14 never has an amount.
- [ ] **06-P1-6 Rules on what customers are owed, R15 to R18** (size M; needs 06-P1-4)
  - Build: duplicates (same contract line and days; same amount alone is only Check), too many, after the end, cost with no customer.
  - Checks: two identical seats on two lines are not a duplicate; one line split in two is not; minimum quantity respected; a credit note removes the claim exactly.
- [ ] **06-P1-9 Rules on time, products and ended contracts, R08 to R12** (size M; needs 06-P1-4)
  - Build: the five rules on rows alone, so that a firm that only uploads files has them: delivery after a contract ended, delivered serials, time and expense rows with a status and an age, written off work, hours over a closed allowance.
  - Checks: each rule against hand values; R08 to R11 without a price give no amount; a time row waiting in a review queue is R10 only after N days and never R02; P4 adds sources for these rules, not rules.
- [ ] **06-P1-7 Explanations, first half** (size M; needs 06-P1-5 and 06-P1-6)
  - Build: `IBillingAuditExplanation`, one class per look-alike family 1 to 6, partial explanations, and the text codes the page shows.
  - Checks: for each family, a test where it explains all, a part and nothing; the unexplained rest equals claim minus explained; removing the explanation's data turns Ready into Check, not into silence.
- [ ] **06-P1-10 Explanations, second half** (size M; needs 06-P1-7 and 06-P1-9)
  - Build: families 7 to 12 from rows: coverage and no-charge status, internal and trial use, supplier terms, double and moved devices, rounding and currency, a "billed from" day.
  - Checks: the same three tests per family; a device moved on the 14th explains nothing for the days it was there; two explanations never explain the same unit and day twice.
- [ ] **06-P1-8 Engine properties and the open firm** (size S; needs 06-P1-10, 06-P1-3 and 06-P0-5)
  - Build: seeded property tests; a test runner that reads the CSV files and an answer file and prints A1 to A6.
  - Checks: identical input gives byte-equal output; splitting a customer's rows over two sources changes nothing; adding a leak adds one finding and changes no other; swapping delivered and billed turns R01 into R16 with the same amount; the open firm has no missed leak and no false alarm; the sealed runner's own scorer gives the same numbers on the open firm.

Exit: the open firm passes; the first sealed set is scored once, with only the totals reported, before any screen is built.

### P2. Module, evidence store, files and mappings

Goal: a firm's files become trusted evidence. Entry: P1 exit.

- [ ] **06-P2-1 Module, permissions and access** (size M; needs 06-P1-1)
  - Build: `CrestApps.OrchardCore.BillingAudit` with manifest and feature constants, the permissions of section 5.9, `IBillingAuditAccessService` with its scope filter, menu `Commerce > Billing audit`, module README and manual pages, lines in the solution and targets files.
  - Checks: feature activation test with only Accounts, Reports and Resources; the feature turns on and off cleanly; an isolation probe for the empty lists.
- [ ] **06-P2-2 Evidence store** (size L; needs 06-P2-1 and 06-P1-2)
  - Build: `EvidenceSourceDefinition` (name, side, time zone, counts only, item kind), `EvidenceIntake` and `EvidencePage` with indexes and migration, `IEvidenceStore` (replace a month, read a customer, list coverage), control totals, retention job, personal data contributor, recipe and deployment steps for definitions (never for rows).
  - Checks: integration on SQLite, PostgreSQL and SQL Server (S1): replacing a month twice equals once; a crash between pages leaves the previous month readable; 200,000 rows for 2,000 customers load within 10 minutes; erasing a person leaves counts unchanged.
- [ ] **06-P2-3 Import targets made from saved settings** (size M; needs 06-P0-2)
  - Build: in Content Transfer, `IContentTransferImportTargetProvider` beside the registered importers, read by `DefaultContentTransferImportTargetResolver` for find, list and permission; docs of the seam.
  - Checks: existing Content Transfer tests unchanged; a provider's target imports, pauses, resumes and returns failed rows; a target whose settings were deleted fails its running import with a clear reason; a person without the target's permission neither lists nor opens it.
- [ ] **06-P2-7 Column profiles in Content Transfer** (size M; needs 06-P2-3)
  - Build: `ImportColumnProfile` in Content Transfer: column to field, constants, date and number format, sign or separate debit and credit columns, a preview of sample rows; editor shape, recipe and deployment step. Nothing in it is about billing, so project 10 can use it for bank files.
  - Checks: 1.234,56 and 1,234.56 need the profile's setting and are never guessed; a missing column is named; 03/04/2026 is read by the profile's format only; round trip through the recipe step.
- [ ] **06-P2-4 External record mappings as a shared block** (size M; needs 06-P0-2)
  - Build: `ExternalRecordMapping`, `IExternalRecordMappingService`, `IExternalRecordMappingSource`, store, index unique on source, kind and external ID, recipe and deployment step. Agree the key with project 05's Import Ledger first (Q10).
  - Checks: two people confirming different targets at once leaves one and tells the other; a refused pair is never suggested; a deleted account leaves its mapping open again, not pointing nowhere; a source that answers wins over a suggestion and never over a person's decision.
- [ ] **06-P2-5 Import profiles and the four templates** (size L; needs 06-P2-2 and 06-P2-7)
  - Build: `EvidenceImportProfile` (a column profile of 06-P2-7 plus side, source, exclusive end and status words to keep or drop), one import target per profile, four ready profiles with template files, a coverage and control total step before an intake is accepted, a page of intakes with a month by source grid of what is present.
  - Checks: the open firm's files import; a file with changed headers is refused with the missing column named; an exclusive end of 1 April is stored as 31 March; an intake whose total differs can be saved but is not complete; journey `BillingAudit/ImportJourneyTests` (upload, map columns, preview, accept) at both widths.
- [ ] **06-P2-6 Items and the mapping list** (size L; needs 06-P2-4 and 06-P1-3)
  - Build: `AuditItem` records with editor, list and recipe step; the mapping list (customers, items, devices) with suggestions, reasons, amount held back, confirm, refuse, pick another and bulk confirm of strong-key matches only.
  - Checks: bulk confirm never touches a name-only suggestion; undoing a confirmed mapping puts its rows back on the list; keyboard-only pass; journey `BillingAudit/MappingJourneyTests`; probe: a person limited to their accounts can't open the list.

Exit: the open firm's five files (devices and licences share the delivered layout) are imported and mapped in a browser; coverage page shows the month as complete.

### P3. Findings and a firm that keeps its tools

Goal: A9, A10 and A11 without any PSA feature. Entry: P2 exit.

- [ ] **06-P3-1 Findings, states and exceptions in the store** (size L; needs 06-P2-1 and 06-P1-7)
  - Build: `AuditFinding`, `AuditException`, managers, `TransitionTable`, stable IDs and fingerprints, history on Timeline, a "settle the missing fact" step for a Check finding, record source for `RecordRef`, observers.
  - Checks: a second run on the same data writes nothing; a changed quantity reopens a dismissed finding with only the new part; an exception of 5 seats leaves 2 of 7; an exception past its end stops explaining on that day.
- [ ] **06-P3-2 The run** (size M; needs 06-P3-1 and 06-P2-2)
  - Build: `BillingAuditRunner`: customers in turn under a lock each, resumable, only customers whose evidence, mappings or exceptions changed unless a full run is asked; a run record with counts, notes on what could not be compared and engine version; monthly and nightly job (a job of #1706 when that is merged, else a background task).
  - Checks: a mapping that was undone clears the findings made with it; two runs at once give each customer one result; a stop half-way resumes; an engine change re-evaluates and shows what moved; one customer's failure doesn't stop the others.
- [ ] **06-P3-3 The finding list and page** (size L; needs 06-P3-2)
  - Build: the list on `<admin-list>` with filters for rule, tier, state, direction, owner and month, grouped by customer and problem; the page with the arithmetic line by line, a day strip of delivered, contracted and billed quantity, evidence rows with file and row number, what was explained, assign, dismiss, make an exception.
  - Checks: journey `BillingAudit/FindingJourneyTests`: find the largest finding, explain where each number comes from, dismiss it, run again; amounts formatted by `IMoneyFormatter`; costs hidden without `ViewBillingAuditCosts`; probes for list, page, search and posted IDs.
- [ ] **06-P3-4 Exceptions and rule settings** (size M; needs 06-P3-1)
  - Build: list and editor of exceptions with an end-date reminder as a follow-up kind; settings per rule (on, limits, smallest amount per currency) and per item (margin floor).
  - Checks: turning a rule off keeps its findings and marks them; the smallest amount applies to a group's sum, so many small leaks are not hidden; recipe round trip.
- [ ] **06-P3-5 Charges to add, and closing from the next export** (size M; needs 06-P3-3)
  - Build: export of chosen findings through `CsvWriter` with a reference per row; state FixPrepared; matching the reference, or customer, item, period and amount, in the next billed intake.
  - Checks: a value that starts with `=` is neutralized; exporting twice keeps one reference; a billed row that covers half leaves half open.
- [ ] **06-P3-6 Reports** (size M; needs 06-P3-3)
  - Build: data sets for findings, exceptions and runs through `IndexedReportDataSet`; reports "Billing audit summary" (found, dismissed, prepared, invoiced, paid; owed by and owed to customers side by side; per currency) and "Dismissed by reason"; figures and trend widgets.
  - Checks: totals equal the list's for every filter; no sum over two currencies; probe per data set.
- [ ] **06-P3-7 Start page and the standalone recipe** (size M; needs 06-P3-5 and 06-P3-6)
  - Build: a Get Started page (sources, files, mappings, first run), a recipe that sets up the audit without PSA features, the Technical Manual page and the User Manual page "Find work you did not bill", and a made-up sample firm to try.
  - Checks: journey `BillingAudit/StandaloneJourneyTests` on a fresh tenant from the recipe reaches a reviewed finding and an export (A11).

Exit: A9, A10 and A11 pass; the second sealed set (standalone firms) is scored.

### P4. The records CrestApps already has

Goal: A12. Entry: P3 exit. All sources here are `[RequireFeatures]` startups of the module; most read `[PR]` types.

- [ ] **06-P4-1 An agreement's terms by day, as a contract** (size M; needs 06-P0-1)
  - Build: move `AgreementTermsTimeline` to `Agreements.Core` behind `IAgreementTermsHistory` in `Agreements.Abstractions` (`GetAsync(agreementId)`: the lines in force on each day, through its renewals, which are agreements of their own); Agreement Billing uses it.
  - Checks: every Agreements and Agreement Billing test unchanged; an amendment dated earlier and one dated later than another give the same history in either order; a renewal with an uplift shows the old price through its last day and the new one after it.
- [ ] **06-P4-2 Contracted from Agreements** (size M; needs 06-P4-1 and 06-P3-2)
  - Build: `AgreementEvidenceSource`: recurring lines with price, frequency, timing, pro-rata and count rule; entitlements as coverage; status and end days; `BillFrom` and `AgreementBillingRecord.Skipped` and `Problem` as explanations or R03 facts; closed periods with their overage for R12.
  - Checks: suspended, renewed early, renewed with uplift and cancelled agreements against hand values; a line billed whole is never R13; family 12 explained.
- [ ] **06-P4-3 Billed from Invoicing** (size M; needs 06-P3-2)
  - Build: `IssuedFrom` and `IssuedThrough` on `InvoiceQuery` and its store; `InvoiceEvidenceSource`: issued lines with discounts and service days, drafts and pending ones as "on its way", credit notes, replaced and void invoices; billable items by state for R10 and R11.
  - Checks: an invoice revised twice counts once; a credit on one of two equal lines hits the right one; an item waiting in billing review is never R02 (section 2, conclusion on overlap).
- [ ] **06-P4-4 Daily record of counted things** (size M; needs 06-P2-2)
  - Build: one recorder job over `ICountedThingSource`s: monitored devices, assets that count on agreements, software licences with seats, contacts; complete only when the sync it follows succeeded.
  - Checks: a failed device sync records no removal; a device moved between customers on the 14th is counted for each on its days; running twice a day records once.
- [ ] **06-P4-5 Time and expenses** (size M; needs 06-P4-3)
  - Build: `TimeEvidenceSource` and `ExpenseEvidenceSource`; the steps of R10 (not submitted, not approved, posting error, no customer, deferred past its day) and reasons for R11; explanations of family 7 from the billing rules and coverage the owners expose, never re-computed here.
  - Checks: the month-end golden data, read on 2 January 2027 with the default N of 30 days, gives zero R10 and R11 (its 47 items after the cut-off are young, not stuck); each step has a planted case that links to the page that resolves it.
- [ ] **06-P4-6 Products and supplier costs** (size M; needs 06-P4-3)
  - Build: deliveries with serials for R09, read from `TrackedUnit.Issues` `[PR]`, which keeps past ones (`IStockIssueObserver` hears only new ones), supplier price lists and received purchase orders as Cost rows for R07 and R18.
  - Checks: a product on a sales order that is invoiced through Orders is not R09; a price list that starts next month gives no R07 today.
- [ ] **06-P4-8 Existing mappings answer first** (size S; needs 06-P2-4)
  - Build: an `IExternalRecordMappingSource` in the monitoring, accounting sync and assets modules, over `RmmAccountMapping`, `AccountingMapping` and `AssetExternalKey`.
  - Checks: a customer mapped in the monitoring settings is not asked for here; changing it there changes the answer here; each source is off with its feature.
- [ ] **06-P4-7 The PSA month, clean and with leaks** (size M; needs 06-P4-2, 06-P4-3, 06-P4-4, 06-P4-5, 06-P4-6 and 06-P4-8)
  - Build: a loader that puts the month-end input on a tenant from the PSA recipe and lets the product bill it (today's golden test builds billable items in a harness, and leaves the overage of hour allowances out because Agreement Billing invoices that when the period closes); an added file of counted things, deliveries and supplier costs that agree with it, and 12 leaks, from an author who builds nothing here; the audit in the PSA recipe's features and roles.
  - Checks: A12, with the audit run after Agreement Billing closed December. Every rule that can apply in-house has at least one of the 12. The golden files are not edited.

Exit: A12 passes on all three databases.

### P5. Corrections

Goal: A7 and A8. Entry: P4 exit.

- [ ] **06-P5-1 Invoicing: a service period and sources that are always reviewed** (size M; needs 06-P0-1)
  - Build: `ServiceStart` and `ServiceEnd` on `BillableItem`, `BillableCandidate` and the invoice line made from them (empty keeps today's behavior); `RequiresReview` on `BillableItemSource`, honored where rules are listed, saved, imported and run.
  - Checks: existing Invoicing and month-end tests unchanged; a rule for such a source is refused by the editor and the recipe step and does nothing when it is already stored; the printed invoice shows the period.
- [ ] **06-P5-2 One-off charges** (size M; needs 06-P5-1 and 06-P3-3)
  - Build: the Fixes feature, `IAuditFixProvider`, preview, `ChargeFixProvider` with one billable item per finding group and price, tax category from the contract line or product, agreement and project set so grouping policies work, and the look-back setting.
  - Checks: a price goes in `PriceOverride` and the contract line's cost in `UnitCost`, so margins stay right; 3 seats at 12.35 for 17 of 31 days gives the same cents as Agreement Billing; preparing twice makes one item; a month found in the same group after that gets an item of its own; an item adjusted in review updates the finding's expected amount; a finding that changed since it was opened is refused with the new numbers; one older than the look-back limit needs the second permission; journey `BillingAudit/ChargeFixJourneyTests` through to a draft invoice.
- [ ] **06-P5-8 Agreement Billing: what a change will still bill** (size M; needs 06-P4-1)
  - Build: `IAgreementBillingPreview.PreviewAsync(agreementId, changed agreement, day)` in Agreement Billing's Abstractions, on the reader that billing itself uses and the real billing record: the charges and credits of the running and next period, by line and days. It saves nothing. The amendment editor may show it too.
  - Checks: for the five rows of the table in section 5.8, and a suspended, a renewed and an automatically collected agreement, the preview equals what the next runs then bill; the record is unchanged after a preview.
- [ ] **06-P5-3 Contract changes by approval** (size L; needs 06-P5-2 and 06-P5-8)
  - Build: approval type `BillingAuditAgreementChange` with sign-in required, a subject version from `JsonFingerprint` `[PR]`, changes to quantity, source, price, new line and end day; the split of section 5.8, computed again at approval, with the amendment and the one-off charge in one step that can be resumed; hand-over to a renewal proposal when the change needs a signature.
  - Checks: for every row of that table and 200 random days between asking and approving, charge plus later agreement invoices equal the full amount with no day twice and none missing; a one-off charge made earlier for the same days is taken off; the agreement changed while the request waited can't be approved; the requester can't approve; an approver who may not make the change is refused with the reason; the approval page says which later invoices Agreement Billing will issue, and that they are charged when it collects automatically.
- [ ] **06-P5-4 Draft credits** (size M; needs 06-P5-2)
  - Build: `CreditFixProvider` on `CreateDraftAsync(invoiceId, amounts, reason)`; an existing draft credit note is shown, not replaced.
  - Checks: never more than is creditable; tax credited at the line's own rates; a line already credited by hand gives nothing.
- [ ] **06-P5-5 From prepared to paid** (size M; needs 06-P5-2 and 06-P5-4)
  - Build: an `IInvoiceObserver` and an `IBillingReviewObserver` that move findings (deleting a draft raises no invoice event, so billed items and the repair cover it); a nightly repair that compares findings with their records; report columns for invoiced and paid.
  - Checks: void, delete draft, take the line off, full credit, write off and reinstate each give the right state, and so do adjust, defer and non-billable in billing review; a missed event is repaired; a part-paid invoice stays Invoiced.
- [ ] **06-P5-6 Proof of no posting and no double billing** (size M; needs 06-P5-3 and 06-P5-5)
  - Build: the integration suite of A7 and A8 with fault points after each write and two concurrent sessions (the S2 kit when it exists, else fixed fault points).
  - Checks: A7 and A8 on SQLite, PostgreSQL and SQL Server; the suite fails when either lock or the re-evaluation is removed (tried once by the reviewer).
- [ ] **06-P5-7 Workflow events and read-only AI tools** (size M; needs 06-P5-5)
  - Build: events Billing Audit Finished and Billing Audit Finding Changed; read-only tools to list and explain findings with the same scope; no tool prepares a fix (project 04 may propose it later under its own rules).
  - Checks: tool access tests; a tool's answer contains no other account's name; probes.

Exit: A7 and A8 pass; the third sealed set (in-house firms, corrections) is scored.

### P6. Connections instead of files

Goal: the same evidence without uploads. Entry: P3 exit. P6 can run beside P4 and P5; 06-P6-2 and 06-P6-5 wait for the P4 items they name.

- [ ] **06-P6-1 Intake from a connected data set** (size M; needs 06-P2-5)
  - Build: the Connections feature: an import profile that reads a connected data set by month after a successful refresh; coverage from the query; incomplete when a page failed.
  - Checks: a source that returns half its pages and then fails gives no complete intake; the same data by file and by connection gives equal evidence; the reader's data set permission is respected.
- [ ] **06-P6-2 A quantity per line, from evidence** (size M; needs 06-P4-1 and 06-P2-6)
  - Build: `IAdditionQuantitySource` gains a default method that receives the line and calls today's method; `ReadQuantityAsync`, the one place every caller reads a count through, passes the line; `EvidenceQuantitySource` ("Counted by Billing audit") returns the item's count on the billing day from a complete intake, else nothing, so the line waits as it does today. This is P-14's quantity source.
  - Checks: existing sources unchanged; two lines with two products get their own counts; an old count is not used silently: the line waits and says which intake is missing.
- [ ] **06-P6-3 A profile for standard cost files** (size S; needs 06-P2-5)
  - Build: a ready import profile for FOCUS cost and usage exports (charge period, billed cost, consumed quantity, SKU, sub-account), with the version named.
  - Checks: the specification's own sample data imports with matching totals; exclusive ends converted.
- [ ] **06-P6-4 First provider: a cloud licence marketplace** (size L; needs 06-P6-1; blocked until the maintainer approves the provider and its name in public code, Q4)
  - Build: a module of its own on `IDataConnectionHttpSender` `[PR]`: customers, subscriptions with quantity, term and price, and cost lines; its webhooks, if any, through the provider inbox.
  - Checks: contract tests on recorded, scrubbed responses, including paging, throttling, a removed customer and an expired sign-in; one read-only run against the provider's test account.
- [ ] **06-P6-5 Monitoring counts by month** (size S; needs 06-P4-4)
  - Build: device kind as an attribute for count rules and a filter for devices without contact, from the monitoring records the PSA already syncs; documentation of using a second monitoring tool by file.
  - Checks: servers and workstations of one customer map to two items; a device silent for 31 days with a 30-day filter stops counting on day 31.

Exit: one source of the open firm runs by connection with the same findings as by file.

### P7. Switching with invoices that match

Goal: A13. Entry: P5 exit. 06-P7-1, 06-P7-2 and 06-P7-5 need nothing of the audit and also help a firm that switches without it, so they may go earlier.

- [ ] **06-P7-1 Recurring lines in the agreements import** (size M; needs 06-P0-1)
  - Build: columns for a recurring line (product, description, quantity or source, price, cost, frequency, timing, pro-rata, start, end, tax category) in Agreements' own import target and the PSA template; rows of one agreement may carry an entitlement, a line, or both; a contract by which another module adds columns to this target. An agreement with a recurring line is added as a draft unless the row says Active, because Agreement Billing invoices active ones.
  - Checks: today's template still imports as it does now; a file with lines and no status starts no billing; a line with a price and no currency fails its row; the toolkit's sample test covers the new columns.
- [ ] **06-P7-5 The first day billed, from the file** (size S; needs 06-P7-1)
  - Build: Agreement Billing adds the columns "Billed from" and "Collection" (by hand unless stated) through that contract, writing `AgreementBillingTerms`.
  - Checks: an agreement activated with "Billed from" 1 April gets no invoice for March and one for April; automatic collection from a file needs the same permission as on the page.
- [ ] **06-P7-2 Opening usage of an entitlement** (size M; needs 06-P7-1)
  - Build: used hours, money or incidents before the go-live day, imported with the agreement and counted once by an Agreements usage provider for the running period only.
  - Checks: 12 of 20 hours used leaves 8; the next period starts full; rollover counts what was really left; balances golden files unchanged.
- [ ] **06-P7-3 The switch check** (size L; needs 06-P7-2, 06-P7-5 and 06-P4-3)
  - Build: the Switching feature: for each past month and customer, expected lines from the imported draft agreements plus imported time and expenses at the imported rates, against the old tool's billed rows; per line Same, Explained (rounding rule, order of discount, text only, billed on another day) or Different with the first cause found. Recurring lines come from `IAgreementBillingForecaster`, once per month on an unsaved copy that holds that month's counts, prices and quantities from the evidence, because the forecaster has one count for the whole span and an imported agreement knows only today's terms. A contract on other than calendar periods (G15) is Different with that cause. Nothing is saved as an agreement charge or an invoice.
  - Checks: the open switching firm (added to 06-P0-5's folder by the same author) matches at 0.00 net; a price raised in month 4 matches in months 3 and 4; a yearly contract from 15 March is reported as such; one cent of difference is Different, never rounded away; ten planted causes are each named; the check changes no agreement, billing record or number sequence.
- [ ] **06-P7-4 Report, parallel month and guide** (size M; needs 06-P7-3)
  - Build: a report of customers ready to switch, with the differences left; a parallel run for the current month; the manual page beside "Moving from another PSA"; what is not carried over, stated on the page.
  - Checks: journey `BillingAudit/SwitchJourneyTests`; a customer with one open difference is never listed as ready.

Exit: A13 passes on the sealed switching firm.

### P8. Proof at size, and one real firm

Goal: A1 to A6, A14, A15 and A16. Entry: P5 exit for the first three; P7 for the last.

- [ ] **06-P8-1 Scale run** (size M; needs 06-P5-6)
  - Build: a seeded generator of counted things and invoices on top of the PSA reference data; benchmarks for the engine and an opt-in load test for the run and pages; results in `docs/engineering/psa/performance.md`'s form.
  - Checks: A14, with memory and database round trips per customer reported; numbers say which machine and database.
- [ ] **06-P8-2 Isolation, permissions and privacy** (size M; needs 06-P5-7)
  - Build: probes for every way in; a two-tenant test; the export and erasure test of a customer's employee; a threat model page beside the PSA's.
  - Checks: A15; the test that lists controllers, endpoints, data sets, tools and import targets of the module fails when one has no probe.
- [ ] **06-P8-3 Sealed score** (size M; needs 06-P8-1 and 06-P8-2)
  - Build: the S4 runner scores final set A. Builders get totals per rule and look-alike family, never cases. A failed criterion is repaired in this item when it is small, else in an item added below it; each repair adds an open test that the builders write from the rule, not from a sealed case. The repaired product is scored on final set B, never again on A.
  - Checks: A1 to A6 on one final set, with the exact limits, the rate per firm and the number of tries beside the result.
- [ ] **06-P8-4 One firm's real month** (size M; needs 06-P7-4 and 06-P8-3; blocked until section 9's firm and agreement exist)
  - Build: the audit on the firm's own site; the count of A1 and A2 by a person at the firm; anonymous counts per rule in this document, if the firm agrees.
  - Checks: A16; no file, name, code or amount of the firm in the repository, an issue or a log.

Exit: every criterion of section 4 has a dated result, or a named person it waits for.

**Count: 59 items**, by phase and size at the end of section 10.

## 7. Tests

Every item with a screen ships its Playwright journey at desktop and phone width, the UX checklist, screenshots and both manuals, as `AGENTS.md` asks. Every new record ships recipe and deployment steps with schemas.

### 7.1 What builders write

- **Unit tests** first for each rule, explanation and count rule, with values worked out by hand in the test.
- **Property tests** (seeded, the seed printed on failure): order of rows and intakes doesn't matter; same input, same output; parts of a period add up; explained plus unexplained equals the claim; a finding's group total equals the sum of its periods; scaling every quantity by 10 scales every amount by 10; adding an unrelated customer changes nothing; over 10,000 random contracts billed correctly by the engine's own expected lines, there is no finding.
- **Integration tests** with `OrchardTestHost` on the three databases for the store, the run, fixes and concurrency.
- **Independent check of the arithmetic**: expected values in the open firm come from a program that shares no code with the engine, as the PSA fixtures do (its decision D-18 `[PR]`). Builders never edit fixtures.

### 7.2 What builders do not see (S3 and S4)

| Set | Content | Author |
| --- | --- | --- |
| Round sets 1 to 3 | Two made-up firms for each of the exits of P1, P3 and P5 (12 to 60 customers, 6 months), to find what is wrong early. Too small to prove A1 to A4: with 80 Ready groups, even none wrong only shows a rate below 3.7 per 100 | Agent team 1 |
| Final sets A and B | Each 12 other firms (12 to 80 customers), 12 months, exports in six layouts, built on the S3 company where it fits, by at least three authors. Each has at least 900 leaks (40 or more per rule, 150 or more owed to customers) and should give 500 Ready and 300 Check groups; when it gives fewer, firms are added before anyone sees a score. B is used only if A fails | Agent team 1 |
| Look-alikes and clean firms | 25 per family of section 5.6 in each final set, added after the leaks by people who don't know which leaks were planted, and two firms of 50 customers with look-alikes and no leaks | Agent team 2 |
| Dirty data | Duplicate rows, a missing page, changed headers, two companies with near names, a customer renamed in month 7, a merged customer, a wrong time zone | Agent team 3 |
| Switching firm | Scored at the exit of P7. Contracts, time and issued invoices of 6 months with ten causes of difference | Agent team 1 |
| Answers | Two independent programs compute the answers; where they differ, a third agent or person decides from the written contract terms before any builder's result is seen | Adjudicator |
| Defects | Changes put in the finished code one at a time (a removed explanation, an off-by-one end date, a missing lock) to see whether the open tests notice | S4 |

- Authors work from the formats of 06-P0-3 and from written contract texts, not from the rules' code. They also write leaks the rule list doesn't have; those are counted apart and shown to the maintainer, because they show what the list misses.
- **Counting.** The unit everywhere in section 4 is a finding group (customer, item, cause), so one wrong match over 12 months is one false alarm and a six-month leak is one find. A finding on a true leak with a wrong amount counts as found for A3 and wrong for A5. A Ready finding on a look-alike counts in A1. Two findings for one leak count one false alarm. The scorer reports counts and the exact binomial bound, never the case.
- Each sealed set is used once for a decision. After a repair a fresh one is used, otherwise the numbers of A1 and A2 say nothing.
- The final sets are ordered in P0 and finished before P8, so their authors can't adapt them to the product.

### 7.3 Compared with what

The old way is a monthly comparison in a spreadsheet. For the open firm and one sealed firm, an agent that knows nothing of the audit does it that way with the same files and a written procedure, and its leaks found, false alarms and steps are reported beside the audit's.

## 8. Risks and the hardest part

**Hardest: deciding that two names or codes are the same thing, almost never wrongly.** One wrong customer match creates dozens of false findings at once and could put one customer's data on another's page. The answer is structural: names never confirm themselves, Ready needs confirmed mappings, a wrong mapping can be undone and takes its findings with it (tested in 06-P2-6 and 06-P3-2), and the mapping list is ordered by money so a person confirms few pairs first.

| Risk | What this plan does |
| --- | --- |
| Contract terms live in people's heads and PDFs, so correct free seats look like leaks | Exceptions with a cap and an end; Check instead of Ready when terms are missing; the first month is expected to produce exceptions, and the pilot counts them |
| Exports differ per firm and change without notice | Profiles instead of code; missing columns refuse the file; control totals |
| Made-up firms share the builders' ideas of what goes wrong | Separate authors, dirty data, leaks outside the rule list, and A16 |
| A correction and Agreement Billing both bill the same days, or neither does | Agreement Billing itself says what it will still bill (06-P5-8), the split is computed at approval, one lock per customer, 06-P5-6 |
| #1558 or its follow-up packages change the seams | 06-P0-1 and the waiting table of section 6; neutral engine; PSA types only in startups of P4 to P7 |
| The audit becomes a second billing review | It holds no billable work; R10 and R11 link to the owner's page |
| Sensitive data of the firm's customers in evidence | Counts only by default for people, short retention, no media library, erasure, no data in logs (counts and IDs only) |
| A firm's contracts run on periods CrestApps doesn't bill | The audit compares any period; the switch check reports those customers as not ready (Q11) |
| Findings used to charge customers for the firm's own mistakes long after | Age shown on each finding; a setting for how far back a charge may be prepared (default 3 months; older ones need a second permission); the choice stays with people |

## 9. What needs a person

| What | Who | Blocks | What goes on without it |
| --- | --- | --- | --- |
| Merge of PR #1558 | Maintainer | Everything here | Nothing, by the maintainer's own "after" (section 6 lists what could) |
| Answers to section 11 | Maintainer | 06-P0-2; Q4 blocks 06-P6-4 | All of P1 to P5 with the defaults |
| Approval of each outside product's name in public code, menus and docs | Maintainer | 06-P6-4 and any later provider | Files and generic connections |
| A test account at that provider, and its terms for partner APIs read | Maintainer | The live run of 06-P6-4 | Recorded responses |
| **A friendly IT firm's real exports**: one closed month, contracts, invoices, device and licence lists, and someone who knows the answers | Maintainer finds it; the firm's owner and its billing person take part | 06-P8-4 (A16) | Everything else; the product is then described as proven on made-up firms only |
| **A data agreement** before any real file is opened: purpose, where the files are kept, who and which agents or model providers may read them, that customers' employees are in them, deletion date, what may be published | The firm and the maintainer, with a lawyer | 06-P8-4 | Same |
| Review of what a firm may charge late, and of wording that reaches a customer | A lawyer or accountant in the firm's country | Nothing in the build; the pilot should have it | The default limit of 3 months |
| Someone who does not build here to run sealed sets and settle disputed answers | S4 owner, or the maintainer | The scores of P1, P3, P5, P7 and P8 | Builders' own tests |

Real files are processed on the firm's own site or a machine the agreement names. They never enter this repository, its issues, CI, or a sealed set, scrubbed or not, unless the agreement says so.

## 10. Dependencies and shared work

- **PR #1558 and its stack.** Entry condition. Packages that touch the same files: see the table in section 6. If WP-21a is merged, the audit adds one insight card per run ("12 new findings"); it does not store findings as cards, because a finding has money, evidence and a life until payment.
- **#1706** (background work as jobs): decides the base class in 06-P3-2, 06-P2-2 and 06-P4-4.
- **#1725** (Invoicing seams): a card for credit notes on their page would let the audit show its finding there. Not required.
- **S1** (project 02): PostgreSQL and SQL Server for 06-P2-2, 06-P4-7 and 06-P5-6. **S2** (project 09): fault points for 06-P5-6, optional. **S3** (project 04): the base of the sealed firms; this project adds contracts, counted things and supplier bills to it. **S4** (project 02): keeps and runs the sealed sets. **S6** (project 10): the audit posts nothing; corrections reach the ledger as invoices and credit notes.
- **Project 04** may use the read-only tools of 06-P5-7. **Project 05** plans the Import Ledger (05-P5-6), next to 06-P2-4: settle Q10 before either is built. **Project 10** plans saved column mappings for bank files: whichever comes first builds 06-P2-7 in Content Transfer and the other uses it.
- **Order.** P0 → P1 → P2 → P3 → P4 → P5 → P7 → P8. P6 can run beside P4 and P5 after P3. 06-P2-3, 06-P2-4, 06-P2-7, 06-P4-1, 06-P5-1, 06-P5-8, 06-P7-1, 06-P7-2 and 06-P7-5 change other blocks and can be reviewed on their own.

| Phase | S | M | L | Items |
| --- | --- | --- | --- | --- |
| P0 Re-check and decide | 4 | 1 | 0 | 5 |
| P1 Engine | 1 | 9 | 0 | 10 |
| P2 Store, files, mappings | 0 | 4 | 3 | 7 |
| P3 Findings, standalone | 0 | 5 | 2 | 7 |
| P4 In-house sources | 1 | 7 | 0 | 8 |
| P5 Corrections | 0 | 7 | 1 | 8 |
| P6 Connections | 2 | 2 | 1 | 5 |
| P7 Switching | 1 | 3 | 1 | 5 |
| P8 Proof | 0 | 4 | 0 | 4 |
| All | 9 | 42 | 8 | 59 |

## 11. Open questions

| # | Decision needed | Recommendation | By default |
| --- | --- | --- | --- |
| Q1 | May the parts listed in section 6 start before #1558 merges? | No code; the formats and sealed firms could, since they need no review of code | Nothing starts |
| Q2 | P-14 names a variance data set in Agreement Billing. Is the audit the one place that compares? | Yes. Agreement Billing keeps the quantity source and the optional true-up line (PN-5) | As recommended |
| Q3 | Should the monitoring and accounting mappings move onto the shared record? | Yes, instead of 06-P4-8 and before the first release that has them, when no migration is needed. In a pull request of their owners | They stay and are read through a source |
| Q4 | Which licence marketplace is first, and may its name appear in public code and docs? | The one the pilot firm uses | 06-P6-4 waits; files are used |
| Q5 | Menu place and name | `Commerce > Billing audit`, beside Billing review; feature name "Billing audit" | As recommended |
| Q6 | Should past invoices of the old tool become CrestApps invoices (for customers' history and open balances)? | Not here. Keep them as evidence; plan open balances with project 10 | Not built |
| Q7 | How far back may a charge be prepared? | 3 months, a setting, older with a second permission | As recommended |
| Q8 | Are findings owed to customers shown by default to everyone who sees findings? | Yes. An audit that hides them would mislead the firm | As recommended |
| Q9 | The limits of 3 and 10 false alarms per 100, and the 95%, 80% and per-family numbers of A3 and A4 | Accept for the first release, review after A16 | As recommended |
| Q10 | One record or two for "this outside record is that record here": the mappings of 06-P2-4 and project 05's Import Ledger? | Two records with one key type and one lookup: a ledger entry comes from a run, a mapping from a person's decision | As recommended |
| Q11 | Should Agreement Billing bill periods from a contract's own day, not only calendar periods? | Decide after 06-P7-3 shows how many contracts of the pilot firm need it; it would be a change of Agreement Billing with its own plan | Those customers are reported as not ready to switch |
| Q12 | Guided upload in Content Transfer (06-P2-3, 06-P2-7), or data pipelines with a "Save billing evidence" destination step? Bank files (10-P6-1) face the same choice | Decide before 06-P2-3. Pipelines build no new import seam but need somebody who can design one; the upload suits billing staff | Built as planned |

## 12. Assumptions and what was not verified

- Nothing was built or run. Statements about behavior come from reading code and its documentation pages at the commits named; `[PR]` facts may be out of date by the merge.
- The stacked pull requests #1712, #1715, #1716, #1717, #1719 and #1722 were read by their titles, file lists or package descriptions, not line by line. #1712's section 27 was read in full for P-14 and PN-5.
- The table in section 5.8 was read from `AgreementBillingReader`, `AgreementBillingCalculator` and `AgreementLinePeriod` and was not run. 06-P5-8's checks are what prove it.
- The binomial limits and pass chances of section 4 are exact values computed for this plan; 06-P0-3 computes them again in the scorer. They treat finding groups as independent draws, which they are only roughly.
- The FOCUS specification site could not be opened from this environment; its period columns were checked through search results of the published specification and of two cloud providers' documentation. The current version and sample files are to confirm against focus.finops.org in 06-P6-3.
- No provider's partner API was studied. Whether a marketplace gives history, or only today's quantities, decides how soon its evidence is useful; confirm in 06-P6-4.
- The rule list comes from the kinds of difference the records can express. It was not checked with a practicing firm; section 7.2 asks authors for leaks outside it, and A16 tests it.
- The scale numbers (200,000 counted things for 2,000 customers, 15 minutes, 1 GB) are targets chosen from the PSA reference size, not measurements. The first measurement is 06-P2-2's load.
- Property and sealed tests assume a firm's contracted terms can be written as rows. Terms that can't (a price "as agreed by e-mail") stay exceptions.
