---
sidebar_label: Professional Services Analytics
title: Professional Services Analytics
description: "The cross-module KPIs of professional services, computed by joining the blocks' data sets by ID: utilization, service levels, realization, agreement profitability, recurring revenue, earned value, unbilled work, DSO and more, with a snapshot every night for the trends."
user_manual:
  - user-manual/service-desk/professional-services-kpis
---

| Feature | Feature ID | What it adds |
| --- | --- | --- |
| **Professional Services Analytics** | `CrestApps.OrchardCore.ProfessionalServices.Analytics` | The **Professional services KPIs** and **Professional services financial KPIs** reports, the nightly KPI snapshot, the **Professional services analytics** report data source with its two snapshot data sets, the **Professional Services KPI Snapshot Taken** workflow event, and the `ViewProfessionalServicesAnalytics`, `ViewProfessionalServicesFinancials`, `ViewSiteWideProfessionalServicesTrends` and `ManageProfessionalServicesInsights` permissions. Depends on Reports and Data Pipelines Core; it reads whichever professional services blocks are enabled. |

Professional Services Analytics owns no business records. Each block publishes its records as a data set of the [Reports](./reports.md) data source catalog (Orchard Core Data Pipelines), and this module reads those data sets **as the person the KPIs are for** and joins them by ID. Every data set applies its own scope, so a person only ever sees KPIs over the records they may see; a data source that is not enabled leaves its records out.

## KPIs

What a block computes itself is taken as the block gives it, so a KPI and the block's own page never disagree: whether a service-level target was met, the balance of an entitlement, the profitability of an agreement, and a project's actual cost and forecast. The other formulas are those of the golden fixture `tests/fixtures/psa/analytics/kpis.json`. Percents are rounded to two places, half away from zero; a KPI whose denominator is zero is empty, never zero. Days are taken in the site's time zone.

| KPI | From | Formula |
| --- | --- | --- |
| Utilization | `TimeApproval.TimeEntries`, `ResourcePlanning.CapacityDays` | Approved minutes on stages in the **Billable** category over capacity minutes of the period's days, per person and in total. |
| Service level attainment | `ServiceLevels.ServiceLevelTimers` | Targets of tickets met over targets that ended in the period, by metric and priority. A target is met when it ended without a breach, as in the [Ticket service level compliance](./tickets/service-level-attainment.md) report. |
| First response and resolution times | `ServiceLevels.ServiceLevelTimers` | Median and 90th percentile (nearest rank) of the business time the targets that ended in the period took. |
| Backlog aging | `Tickets.Tickets` | Open tickets by local days since they were opened: 0-1, 2-7, 8-30, 31+. |
| First contact resolution, CSAT, reopen rate | `Tickets.Tickets` | Solved tickets with one agent reply (`AgentReplyCount`) and no reopen; average rating, and ratings given over the requesters who were asked for one (`RatingRequested`); solved tickets reopened. |
| Billable realization | Time entries, rates, `Invoicing.BillingReviewItems` | Amount billed for billable time over its value at standard rates. |
| Effective hourly rate and agreement profitability | `Agreements.AgreementRegister`, the Agreements block's `AgreementProfitabilityService` | Revenue per hour worked; revenue less labor at cost, expenses and parts, of each agreement in force in the period. See [Agreement profitability](#agreement-profitability). |
| Entitlement consumption | `Agreements.AgreementBalances` | The balance of each hours and incidents entitlement in the period that holds today, whatever the report's dates: its allowance, what was used, the share used of everything available (the allowance, what was carried over and what was bought), and the day it runs out at the pace so far when that is before the period ends. |
| MRR, ARR and churn | `Agreements.AgreementRegister`, `Agreements.AgreementRecurringLines` | Monthly recurring revenue at the start and end, new and churned, ARR = 12 × MRR at the end. See [Recurring revenue](#recurring-revenue). |
| Project margin and EAC | `Projects.Projects`, `Projects.ProjectTasks`, `Projects.ProjectBudgets`, `Agreements.AgreementMilestones` | The budget (BAC), the actual cost and the forecast at completion (EAC) are those the [project's page](./projects.md#budgets-actuals-and-change-orders) shows, as of now. From them come the earned value (BAC × percent complete), CPI, ETC, VAC and forecast margin. An invoiced agreement milestone counts for the project whose milestone it is due on. |
| Unbilled work | `Invoicing.BillingReviewItems` | Approved items not on an invoice, aged from the item's day: 0-30, 31-60, 61-90, 91+. Items waiting for review, deferred or marked non-billable are not counted. |
| DSO and receivables aging | `Invoicing.Invoices`, `Invoicing.InvoicePayments`, `Invoicing.CreditNotes` | Receivables over credit sales × days in the period; receivables by days past due. What an invoice owed on a day is its total less the payments recorded and credit notes issued by then. See [Money](#money). |
| Time approval compliance | `TimeApproval.TimeApprovalCompliance` | Weeks submitted by the day after the week ends over weeks expected. |
| Change success rate | `Changes.Changes` | Changes implemented in the period without a back-out. |

### Agreement profitability

Every module that knows revenue or costs of an agreement registers an `IAgreementProfitabilitySource`, so the figures are the agreement's own. They need `ViewAgreementFinancials`; without it the report says that no profitability is shown. Each source counts an amount on its own day:

| Amount | From | Counted on |
| --- | --- | --- |
| Labor cost | Time Approval: approved and posted time charged to the agreement, at the cost rate it was approved at | The day the work started, in the time zone of the person's approval |
| Expenses | Expenses: approved expenses of the agreement, or of a project of it | The day of the expense |
| Revenue of time, expenses and other billed work | Agreement Billing: billing review items posted to an issued invoice, less what was credited | The day of the item, which is the day of the work or the expense |
| Recurring lines, milestones and overage | Agreement Billing: what it invoiced for the agreement, less what was credited | The first day of the service, or the due day when it has none |

So the cost of work and what was billed for it count in the same period, whatever day the invoice was issued. Amounts are before tax. One in another currency than the agreement's is converted at the rate of its day; an agreement with an amount no rate is known for is left out, and the report says so. The result is converted to the reporting currency at the rate of the period's last day.

### Recurring revenue

An agreement's recurring revenue is what its recurring lines bill a month: quantity × unit price, a quarterly line counted as a third and a yearly one as a twelfth. A line whose quantity comes from a source, such as the account's contacts or devices, counts what the source gives today (the `CurrentQuantity` of `Agreements.AgreementRecurringLines`), the quantity the next billing reads; a line whose source can't tell is left out.

Only an agreement that bills counts:

- An **Active** agreement counts from its start day until the day after its end day, if it has one.
- A **Canceled** agreement counted until the day it was cancelled (`CanceledUtc`); its end day stays the last day it was agreed to run.
- An **Expired** or **Renewed** agreement counted until the day after its end day.
- A **Draft**, an agreement waiting for a signature (**PendingSignature**) and a **Paused** one don't count.

A renewal (`ParentAgreementId` set) continues the agreement it renews: the renewal is not new MRR and the version it replaced is not churn.

### Money

All money is in one reporting currency: the base currency of [Exchange Rates](./exchange-rates.md) when that feature is on, else the currency most invoices, billable items and recurring lines are in.

- An invoice is taken at the rate it was issued at (`TotalInBaseCurrency`), and its lines, payments and credits at that same rate. Drafts, invoices waiting for approval and void ones are left out.
- An invoice line belongs to the agreement and project of the billable item it came from. A line [Agreement Billing](./agreements-invoicing.md) made belongs to its agreement, and a milestone's line also to the project of the task the milestone is due on. The rest of the total, such as tax, belongs to none.
- A payment counts on the day it was recorded, a credit note on the day it was issued. Anything else that lowered what is due, such as an adjustment, counts on the invoice's issue day.
- Billable items in another currency are converted at the rate of their day; recurring lines, project budgets and costs, and the profitability of agreements at the rate of the period's last day.

An amount with no exchange rate to the reporting currency is left out, never added as is.

### Incomplete data

When a data set can't be read, has more than 200,000 rows (only the first are read), or has amounts with no exchange rate, or the profitability of an agreement can't be shown, the report starts with an **Incomplete data** table that names the data set and what is left out, so a figure that is too low doesn't look complete. The professional services KPIs report lists only what affects it (it shows no money).

### What the data sets don't publish yet

Some inputs have no data set or source yet, so the reports leave them out rather than guess:

- **Parts cost** is 0 until a module registers an `IAgreementProfitabilitySource` that adds the parts used under an agreement, and **first-time fix** needs the work order visits of Dispatch.
- **Account health** needs the signal providers of each block; the score itself is computed (and tested against the fixture) once signals are given.
- **Schedule performance (SPI)** needs a published project baseline; without one the planned value is 0 and SPI is empty.
- The **Tickets** data set has no first-solve time or agent reply count before it, so the last solve and the public replies stand in for them.

## Reports and dashboards

| Report | Name | Permission |
| --- | --- | --- |
| **Professional services KPIs** | `professional-services-kpis` | `ViewProfessionalServicesAnalytics` |
| **Professional services financial KPIs** | `professional-services-financial-kpis` | `ViewProfessionalServicesFinancials` |

Both are under **Reports** → **Executive**. They run on a date range (the last 30 days by default; the dashboard tiles use this month) and show figures, the tables behind them and, to people with `ViewSiteWideProfessionalServicesTrends`, a trend chart from the snapshots. People are shown by their display name and agreements by number and name.

| Report | Tables |
| --- | --- |
| **Professional services KPIs** | Service levels, utilization by person, entitlement consumption (each entitlement of hours or incidents: allowance, used, percent used and the day it runs out at the pace so far). An entitlement of money isn't shown here, as this report shows no money. |
| **Professional services financial KPIs** | Agreement profitability (each agreement with revenue, time or costs in the period), project margin (budget, actual cost, estimate at completion, forecast margin and billed to date of each project with a budget or costs), receivables aging, unbilled work by age. |

 Each figure links to the list it comes from, so a tile on the [admin dashboard](./reports.md#dashboard-widgets) opens the tickets, time approvals, billing review, invoices or changes behind it. The [Professional Services recipe](./professional-services.md#role-dashboards) adds a **Professional services KPIs** tile for the managers and a **Financial KPIs** tile for Finance and Executive. A KPI with nothing to measure, such as first contact resolution when no ticket was solved, has no value: its figure says **No data** and leaves out the line under it, such as "90% within ..." or "0 of 0 solved tickets."; a table cell shows `-`. How service level attainment and DSO are worked out is the tooltip of the information icon beside their names.

## Snapshots

The **Professional Services KPI Snapshot** background task runs every night (02:30 by default; change it under **Configuration** → **Tasks**). It computes the month to date up to yesterday as the site's super user and keeps one snapshot per day, replacing yesterday's if it runs again. Snapshots are derived data, so they have no recipe or deployment step: a new site builds its own from its records.

The task is measured through the background task meters of `CrestAppsOrchardCoreTelemetry` (outcome, items, last success); its tags never carry record IDs.

| Data set | Rows | Permission |
| --- | --- | --- |
| `ProfessionalServicesAnalytics.KpiSnapshots` | One per day: utilization, service level attainment, response and resolution medians, first contact resolution, CSAT, reopen rate, open tickets, time approval compliance and change success. | `ViewSiteWideProfessionalServicesTrends` and `ViewProfessionalServicesAnalytics` |
| `ProfessionalServicesAnalytics.FinancialKpiSnapshots` | One per day: realization, MRR, ARR, churn, unbilled work, receivables and DSO. | `ViewSiteWideProfessionalServicesTrends` and `ViewProfessionalServicesFinancials` |

A snapshot counts the records of the whole site, not those its reader may see. So the trend charts of the two reports and both data sets need `ViewSiteWideProfessionalServicesTrends` on top of the permission for the figures: a project manager who sees their own projects gets the KPIs of those and no trend.

Money is in its own data set, so a person without `ViewProfessionalServicesFinancials` never reads it, in a report, the Report Builder or a data pipeline.

## Insight cards

Every night (02:45 by default) the **Professional Services Insight Cards** background task looks for two kinds of trouble in the records, with fixed rules and no AI, and keeps a card for each record it finds. The cards are derived data, so they have no recipe or deployment step; a card is never recomputed when a page shows it.

**Ticket volume.** The tickets created in the latest window (7 days) are counted on the whole site, on each desk and for each account, and compared with the windows of the same length before them (8 by default, the usual volume). A spike has at least the fewest tickets set (10), is more than the standard deviations set (2) over the mean of the usual volume, and is at least the increase set (50%) over it. It is high when the tickets doubled. Nothing is compared until the records reach back over every window.

**At-risk agreement.** An active agreement gets one card that lists every reason that holds:

| Reason | When | Severity |
| --- | --- | --- |
| Entitlement burn | An entitlement (not Unlimited) has at least 50% used, and 25 points more used than the share of its period gone. The card says the day it runs out at this rate. | High when all used |
| Ending without renewal | Its last day is within 60 days and no agreement renews it. | High within 14 days |
| Loss or low margin | Over the last 90 days it lost money, or its margin is under 20%, as the [agreement's own profitability](#agreement-profitability) gives it. **Financial.** | Loss high, low margin medium |
| Service level breaches | 3 or more of its account's tickets created in the last 30 days breached a service level target, running or ended. | High at twice the minimum |
| Rising tickets | Its account has a ticket volume spike. | As the spike |

Set the thresholds, or turn the detection off, under **Settings** → **Professional services analytics** (`ManageProfessionalServicesAnalyticsSettings`). A value out of its range is refused on the form; one a recipe's `Settings` step imports as `ProfessionalServicesInsightSettings` is brought into its range.

**Dismiss and handle.** A card is shared, so what one person does to it shows to everyone. **Dismiss**, **Mark handled**, **Open again** and an AI explanation need `ManageProfessionalServicesInsights`, and every reason of the card: a person who sees it in part, such as without its loss, sees what they may and no buttons. Each card has a fingerprint: its reason codes and severity. **Dismiss** a card that needs nothing, or **Mark handled** one you dealt with; it stays so on the nights that find the same fingerprint, with its figures kept up to date, and opens again when the fingerprint changes, such as an agreement that ends in 7 days instead of 20. **Open again** undoes either. A card whose signal is gone is cleared, and deleted 180 days later. On a night a data set can't be read, the cards with a reason worked out from it stay as they are, so a dismissed card doesn't open again when the data set reads again.

**Who sees what.** The cards are found as the site's super user and filtered for each viewer when they are shown, through the same data sets the KPIs read as the viewer: a person needs `ViewProfessionalServicesAnalytics`; a financial reason needs `ViewProfessionalServicesFinancials`; a reason built on tickets shows only to a person who sees as many tickets in its range; an agreement card only to a person who sees the agreement. A card with no reason left is hidden.

**Where.** **Reports** → **Professional services insights** (`/Admin/professional-services/insights`) lists the cards, most severe first, filtered by state and kind; each card links to its agreement, account or desk's tickets. The **Professional Services Insights** admin dashboard widget (with Admin Dashboard on) shows the most severe open cards (5 by default) to people with `ViewProfessionalServicesAnalytics`; the [Professional Services recipe](./professional-services.md#role-dashboards) adds it below the KPIs.

**AI explanation.** With [AI Suggestions](../ai/suggestions.md) on and a model set up, **Explain with AI** drafts what the reasons say and one next step, for a person who may change the card and has `RequestAISuggestions` (prompt `professional-services-insight-explanation`, kind `ProfessionalServicesInsightExplanation`). The draft waits in AI Suggestions; accepting it puts it on the card, and the card shows it to people who see every reason. With AI Agent on too, the `suggestProfessionalServicesInsightExplanation` tool joins the AI Suggestions Agent. With no AI model the cards show their reasons as they are.

## Workflows

| Activity | Kind | Input |
| --- | --- | --- |
| **Professional Services KPI Snapshot Taken** | Event | `Date` and every KPI of the snapshot by name, such as `UtilizationPercent` and `Dso`. |

Use it, for example, to notify the service manager when service level attainment falls under a target.

## Permissions

| Permission | Lets a person | Default |
| --- | --- | --- |
| `ViewProfessionalServicesAnalytics` | See the service and delivery KPIs, over the records they may see. | Administrator; the Professional Services recipe gives it to the managers and Executive. |
| `ViewProfessionalServicesFinancials` | See the financial KPIs too. Implies `ViewProfessionalServicesAnalytics`. | Administrator; the Professional Services recipe gives it to Finance and Executive. |
| `ViewSiteWideProfessionalServicesTrends` | See the trends and the snapshot data sets, which count the whole site. Security critical. Implies nothing and is implied by nothing but `SiteOwner`. | Administrator; the Professional Services recipe gives it to Service Manager, Finance and Executive. |
| `ManageProfessionalServicesInsights` | Dismiss, handle, open again and explain an insight card, when they see every reason of it. | Administrator; the Professional Services recipe gives it to the managers, Finance and Executive. |
| `ManageProfessionalServicesAnalyticsSettings` | Set the thresholds of the insight cards under **Settings** → **Professional services analytics**. | Administrator. |

## Testing

`ProfessionalServicesKpiGoldenTests` runs every case of `tests/fixtures/psa/analytics/kpis.json` on its fixed data set `dec-2026` and compares the whole result in the fixture's shape. The fixture's values for what the blocks compute are worked out in the test with the blocks' own calculators. The fixture also covers first-time fix, account health, the schedule index and quarterly and yearly recurring amounts, which no report shows yet.

`ProfessionalServicesKpiLoaderTests` (in `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests`) stores records on a tenant set up from the Professional Services recipe through the blocks' own services and runs the real loader and reports over them: agreements in every status, a renewal, a line priced per contact, invoices and work in two currencies, a payment after the period, items that are not billable and capacity over a past period. `ProfessionalServicesKpiDataLoaderTests` checks that a data set that fails or is cut off is reported, and that met targets, profitability and project costs are the blocks' own.

`ProfessionalServicesInsightDetectorTests` runs the detection on `tests/fixtures/psa/analytics/insights.json`: a spike on one account and its desk, steady and quiet accounts that are not spikes, and one agreement for each at-risk reason (and some that must not be flagged), with every expected card and figure. `ProfessionalServicesInsightsTests` (professional services integration tests) runs the nightly detection on a tenant, dismisses a card through the signal changing, and opens the Insights page and the dashboard as people with and without the financial, agreement and `ManageProfessionalServicesInsights` permissions. `ProfessionalServicesInsightAccessTests` covers who may change a card, and `ProfessionalServicesInsightsJourneyTests` (Playwright) walks the page as a viewer and as a manager.
