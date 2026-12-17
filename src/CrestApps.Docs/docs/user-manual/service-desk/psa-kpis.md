---
sidebar_label: PSA KPIs
title: PSA KPIs
description: "See how the service desk, the team and the business are doing: utilization, service levels, satisfaction, realization, recurring revenue, unbilled work and DSO, with a trend from a snapshot every night."
technical_manual:
  - modules/psa-analytics
---

The **PSA KPIs** bring together figures that no single list shows: how much of the team's time is billable, how often tickets meet their service levels, how much of the work is billed, and how quickly clients pay.

| | |
| --- | --- |
| **Menu** | **Reports** → **Executive** → **PSA KPIs** and **PSA financial KPIs**, and the tiles on the admin dashboard |
| **Permission** | View PSA KPIs; View PSA financial KPIs for the money |
| **Feature** | PSA Analytics |

<AskYourAdmin />

## Read the KPIs

1. Go to **Reports** → **Executive** and open **PSA KPIs** (or **PSA financial KPIs**).
2. Choose the dates. The report opens on the last 30 days.
3. Read the figures at the top. Select a figure to open the list behind it: the tickets, the time approvals, the billing review, the invoices or the changes.
4. Scroll down for the tables behind the figures (service levels per priority, utilization per person, the hours each agreement grants and how many are used, the profit of each agreement, the margin of each project, the age of what is owed and of unbilled work) and the trend since the snapshots began.

If the report starts with **Incomplete data**, some records were left out: a list couldn't be read, had too many records, or had amounts in a currency with no exchange rate. The figures below it may be too low until that is fixed; ask your administrator, or add the missing exchange rate.

You only see KPIs over the records you may see. A team lead who sees their team's time sees their team's utilization; a person without the financial permission doesn't see the financial report or its tile.

## What each KPI means

| KPI | What it tells you |
| --- | --- |
| **Utilization** | The share of the team's available time spent on billable work. |
| **Service level attainment** | The share of first responses and resolutions that met their target. |
| **First response and resolution times** | The typical (median) time and the time 9 in 10 tickets stay under. |
| **First contact resolution** | Tickets solved with no more than one reply. |
| **CSAT** | The average satisfaction rating, and how many surveys were answered. |
| **Reopen rate** | Solved tickets that were opened again. |
| **Open tickets** | Tickets still open today, by age. |
| **Realization** | What was billed for billable time, compared with its value at standard rates. |
| **MRR, ARR and churn** | Monthly and yearly recurring revenue from active agreements, and the share lost to cancellations. Drafts and agreements waiting for a signature don't count; a renewal is neither new revenue nor a loss. |
| **Entitlement consumption** | How many of the hours an agreement grants a month were used, and when they run out at this pace. |
| **Project margin** | Each project's budget, cost so far, estimated cost at completion and forecast margin. |
| **Unbilled work** | Approved work and expenses not yet on an invoice, by age. Work waiting for review or marked non-billable is not counted. |
| **DSO** | How many days of sales are still owed, on average. |
| **Time approval compliance** | Weekly timesheets submitted on time. |
| **Change success rate** | Changes implemented without being backed out. |

A figure that says **No data** had nothing to measure, such as no tickets solved in the period; it never means zero. Point at the information icon beside a figure's name, where there is one, to read how it is worked out.

## Trends

Every night the site keeps a snapshot of the month's KPIs so far. The trend charts and the **PSA analytics** data source in the Report Builder use these snapshots, so you can chart utilization or DSO over months. The snapshots start the night after PSA Analytics is turned on.
