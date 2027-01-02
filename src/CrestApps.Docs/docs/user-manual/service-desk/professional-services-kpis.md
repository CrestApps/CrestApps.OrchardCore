---
sidebar_label: Professional services KPIs
title: Professional services KPIs
description: "See how the service desk, the team and the business are doing: utilization, service levels, satisfaction, realization, recurring revenue, unbilled work and DSO, with a trend from a snapshot every night."
technical_manual:
  - modules/professional-services-analytics
---

The **Professional services KPIs** bring together figures that no single list shows: how much of the team's time is billable, how often tickets meet their service levels, how much of the work is billed, and how quickly clients pay.

| | |
| --- | --- |
| **Menu** | **Reports** → **Executive** → **Professional services KPIs** and **Professional services financial KPIs**, **Reports** → **Professional services insights**, and the tiles on the admin dashboard |
| **Permission** | View professional services KPIs; View professional services financial KPIs for the money; View professional services trends for the whole site for the trends; Manage professional services insights to dismiss or handle an insight card |
| **Feature** | Professional Services Analytics |

<AskYourAdmin />

## Read the KPIs

1. Go to **Reports** → **Executive** and open **Professional services KPIs** (or **Professional services financial KPIs**).
2. Choose the dates. The report opens on the last 30 days.
3. Read the figures at the top. Select a figure to open the list behind it: the tickets, the time approvals, the billing review, the invoices or the changes.
4. Scroll down for the tables behind the figures (service levels per priority, utilization per person, the hours each agreement grants and how many are used, the profit of each agreement, the margin of each project, the age of what is owed and of unbilled work) and, if you may see the whole site's figures, the trend since the snapshots began.

If the report starts with **Incomplete data**, some records were left out: a list couldn't be read, had too many records, or had amounts in a currency with no exchange rate. The figures below it may be too low until that is fixed; ask your administrator, or add the missing exchange rate.

You only see KPIs over the records you may see. A team lead who sees their team's time sees their team's utilization; a person without the financial permission doesn't see the financial report or its tile.

## What each KPI means

| KPI | What it tells you |
| --- | --- |
| **Utilization** | The share of the team's available time spent on billable work. |
| **Service level attainment** | The share of first responses and resolutions that met their target. |
| **First response and resolution times** | The typical (median) time and the time 9 in 10 tickets stay under. |
| **First contact resolution** | Tickets solved with one reply from an agent and not reopened. A ticket closed without an answer isn't one. |
| **CSAT** | The average satisfaction rating, and how many surveys were answered. |
| **Reopen rate** | Solved tickets that were opened again. |
| **Open tickets** | Tickets still open today, by age. |
| **Realization** | What was billed for billable time, compared with its value at standard rates. |
| **MRR, ARR and churn** | Monthly and yearly recurring revenue from active agreements, and the share lost to cancellations. Drafts and agreements waiting for a signature don't count; a renewal is neither new revenue nor a loss. |
| **Entitlement consumption** | How much of the hours or incidents an agreement grants was used in its current period, and when it runs out at this pace. |
| **Agreement profitability** | What each agreement earned and cost in the period: billed work and recurring charges against time, expenses and parts. Work, and what was billed for it, count on the day of the work. |
| **Project margin** | Each project's budget, cost so far, estimated cost at completion and forecast margin, the same figures as on the project. |
| **Unbilled work** | Approved work and expenses not yet on an invoice, by age. Work waiting for review or marked non-billable is not counted. |
| **DSO** | How many days of sales are still owed, on average. |
| **Time approval compliance** | Weekly timesheets submitted on time. |
| **Change success rate** | Changes implemented without being backed out. |

A figure that says **No data** had nothing to measure, such as no tickets solved in the period; it never means zero. Point at the information icon beside a figure's name, where there is one, to read how it is worked out.

## Trends

Every night the site keeps a snapshot of the month's KPIs so far. The trend charts and the **Professional services analytics** data source in the Report Builder use these snapshots, so you can chart utilization or DSO over months. The snapshots start the night after Professional Services Analytics is turned on.

A snapshot counts the whole site, while the rest of the report counts the records you may see. So the trends show only to people with the **View professional services trends for the whole site** permission; without it the report has no trend chart.

## Insight cards

Every night the site looks for two kinds of trouble and puts a card for each on **Reports** → **Professional services insights** and on the **Insights** tile of the admin dashboard:

- **Ticket volume spike**: many more tickets than usual in the last week, on the whole site, a desk or an account.
- **Agreement at risk**: an active agreement with one or more reasons, each on its own line: hours used faster than the month goes by, an end date coming with no renewal, a loss or a thin margin, tickets that missed their service level targets, or a spike in its account's tickets.

The cards are found by fixed rules, not by AI, so the same records always give the same cards. Select a card's title to open its agreement, account or desk's tickets.

1. Go to **Reports** → **Professional services insights**. The open cards come first, most severe at the top.
2. Read the reasons. You only see the cards and reasons over the records you may see; the money reasons need the financial permission.
3. When you've dealt with a card (you need the **Manage professional services insights** permission, and must see all its reasons, because everyone shares the card), select **Mark handled**. If it needs nothing, select **Dismiss**. Either way it stays out of the open list until its signal changes, such as an agreement that now ends in a week; then it opens again. Pick **Handled** or **Dismissed** in the state filter to see them, and **Open again** to bring one back.
4. If AI is set up and you may change the card, select **Explain with AI** for a draft of what the reasons mean and a next step. Check it in AI Suggestions and accept it to put it on the card for everyone who sees all its reasons.

Your administrator sets how big a spike must be, how soon an end date counts and the other thresholds under **Settings** → **Professional services analytics**.
