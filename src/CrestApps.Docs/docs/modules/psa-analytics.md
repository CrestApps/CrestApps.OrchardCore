---
sidebar_label: PSA Analytics
title: PSA Analytics
description: "The cross-module KPIs of the PSA, computed by joining the blocks' data sets by ID: utilization, service levels, realization, agreement profitability, recurring revenue, earned value, unbilled work, DSO and more, with a snapshot every night for the trends."
user_manual:
  - user-manual/service-desk/psa-kpis
---

| Feature | Feature ID | What it adds |
| --- | --- | --- |
| **PSA Analytics** | `CrestApps.OrchardCore.Psa.Analytics` | The **PSA KPIs** and **PSA Financial KPIs** reports, the nightly KPI snapshot, the **PSA analytics** report data source with its two snapshot data sets, the **PSA KPI Snapshot Taken** workflow event, and the `ViewPsaAnalytics` and `ViewPsaFinancials` permissions. Depends on Reports and Data Pipelines Core; it reads whichever PSA blocks are enabled. |

PSA Analytics owns no business records. Each block publishes its records as a data set of the [Reports](./reports.md) data source catalog (Orchard Core Data Pipelines), and this module reads those data sets **as the person the KPIs are for** and joins them by ID. Every data set applies its own scope, so a person only ever sees KPIs over the records they may see; a data source that is not enabled leaves its records out.

## KPIs

The formulas are those of plan section 19 and the golden fixture `tests/fixtures/psa/analytics/kpis.json`. Percents are rounded to two places, half away from zero; a KPI whose denominator is zero is empty, never zero. Days are taken in the site's time zone.

| KPI | From | Formula |
| --- | --- | --- |
| Utilization | `TimeApproval.TimeEntries`, `ResourcePlanning.CapacityDays` | Approved minutes on stages in the **Billable** category over capacity minutes, per person and in total. |
| Service level attainment | `Tickets.TicketServiceLevelAttainment` | Timers met over timers completed in the period, by metric and priority. |
| First response and resolution times | `Tickets.TicketServiceLevelAttainment` | Median and 90th percentile (nearest rank) of the elapsed business time. |
| Backlog aging | `Tickets.Tickets` | Open tickets by local days since they were opened: 0-1, 2-7, 8-30, 31+. |
| First contact resolution, CSAT, reopen rate | `Tickets.Tickets` | Solved tickets with at most one reply before the solve; average rating and response rate; solved tickets reopened. |
| Billable realization | Time entries, rates, `Invoicing.BillingReviewItems` | Amount billed for billable time over its value at standard rates. |
| Effective hourly rate and agreement profitability | Time entries, invoice lines, `Expenses.ExpenseItems` | Revenue per hour worked; revenue less labor at cost rates, expenses and parts. |
| Entitlement consumption | Time entries, `Agreements.AgreementBalances` | Minutes used over minutes granted, with the forecast day the hours run out at the pace so far. |
| MRR, ARR and churn | `Agreements.AgreementRegister`, `Agreements.AgreementRecurringLines` | Monthly recurring revenue at the start and end, new and churned, ARR = 12 × MRR at the end. |
| Project margin and EAC | `Projects.Projects`, `Projects.ProjectTasks`, `Projects.ProjectBudgetLines` | Earned value (BAC × percent complete), CPI, EAC = BAC / CPI, ETC, VAC, forecast margin. |
| Unbilled work | `Invoicing.BillingReviewItems` | Approved items not on an invoice, aged from the approval day: 0-30, 31-60, 61-90, 91+. |
| DSO and receivables aging | `Invoicing.Invoices` | Receivables over credit sales × days in the period; receivables by days past due. |
| Time approval compliance | `TimeApproval.TimeApprovalCompliance` | Weeks submitted by the day after the week ends over weeks expected. |
| Change success rate | `Changes.Changes` | Changes implemented in the period without a back-out. |

### What the data sets don't publish yet

Some inputs of plan section 19 have no data set yet, so the reports leave them out rather than guess:

- **Parts cost** and **first-time fix** need the work order visits and parts of Dispatch and Inventory.
- **Account health** needs the signal providers of each block; the score itself is computed (and tested against the fixture) once signals are given.
- **Schedule performance (SPI)** needs a published project baseline; without one the planned value is 0 and SPI is empty.
- The **Tickets** data set has no first-solve time or agent reply count before it, so the last solve and the public replies stand in for them.

## Reports and dashboards

| Report | Name | Permission |
| --- | --- | --- |
| **PSA KPIs** | `psa-kpis` | `ViewPsaAnalytics` |
| **PSA Financial KPIs** | `psa-financial-kpis` | `ViewPsaFinancials` |

Both run on a date range (the last 30 days by default; the dashboard tiles use this month) and show figures, the tables behind them and a trend chart from the snapshots. Each figure links to the list it comes from, so a tile on the [admin dashboard](./reports.md#dashboard-widgets) opens the tickets, time approvals, billing review, invoices or changes behind it. The [PSA recipe](./psa.md#role-dashboards) adds a **PSA KPIs** tile for the managers and a **Financial KPIs** tile for Finance and Executive. A KPI with nothing to measure, such as first contact resolution when no ticket was solved, has no value: its figure says **No data** and leaves out the line under it, such as "90% within ..." or "0 of 0 solved tickets."; a table cell shows `-`. How service level attainment and DSO are worked out is the tooltip of the information icon beside their names.

## Snapshots

The **PSA KPI Snapshot** background task runs every night (02:30 by default; change it under **Configuration** → **Tasks**). It computes the month to date up to yesterday as the site's super user and keeps one snapshot per day, replacing yesterday's if it runs again. Snapshots are derived data, so they have no recipe or deployment step: a new site builds its own from its records.

The task is measured through the background task meters of `CrestAppsOrchardCoreTelemetry` (outcome, items, last success); its tags never carry record IDs.

| Data set | Rows | Permission |
| --- | --- | --- |
| `PsaAnalytics.KpiSnapshots` | One per day: utilization, service level attainment, response and resolution medians, first contact resolution, CSAT, reopen rate, open tickets, time approval compliance and change success. | `ViewPsaAnalytics` |
| `PsaAnalytics.FinancialKpiSnapshots` | One per day: realization, MRR, ARR, churn, unbilled work, receivables and DSO. | `ViewPsaFinancials` |

Money is in its own data set, so a person without `ViewPsaFinancials` never reads it, in a report, the Report Builder or a data pipeline.

## Workflows

| Activity | Kind | Input |
| --- | --- | --- |
| **PSA KPI Snapshot Taken** | Event | `Date` and every KPI of the snapshot by name, such as `UtilizationPercent` and `Dso`. |

Use it, for example, to notify the service manager when service level attainment falls under a target.

## Permissions

| Permission | Lets a person | Default |
| --- | --- | --- |
| `ViewPsaAnalytics` | See the service and delivery KPIs, over the records they may see. | Administrator; the PSA recipe gives it to the managers and Executive. |
| `ViewPsaFinancials` | See the financial KPIs too. Implies `ViewPsaAnalytics`. | Administrator; the PSA recipe gives it to Finance and Executive. |

## Testing

`PsaKpiGoldenTests` runs every case of `tests/fixtures/psa/analytics/kpis.json` on its fixed data set `dec-2026` and compares the whole result in the fixture's shape.
