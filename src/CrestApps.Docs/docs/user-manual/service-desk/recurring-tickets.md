---
sidebar_label: Recurring tickets
title: Open Tickets on a Schedule
description: "Open a ticket from a template on a repeat rule, such as each account's monthly server check, a few days ahead and once per occurrence."
technical_manual:
  - modules/tickets/recurring-tickets
---

Some work comes back on a calendar: a monthly server check, a quarterly review, a yearly license renewal. A recurring ticket opens a ticket from a template on each occurrence, for the account, desk, team and assignee you choose.

| | |
| --- | --- |
| **Menu** | **Service desk** → **Recurring tickets** |
| **Permission** | **Manage recurring tickets** |
| **Feature** | Recurring Tickets (it brings Ticket Templates) |

<AskYourAdmin />

## Set up a recurring ticket

1. Make the [ticket template](ticket-templates.md) each occurrence opens.
2. Go to **Service desk** → **Recurring tickets** and select **Add recurring ticket**.
3. In **General**, give it a **Name**, choose the **Ticket template** and leave **Open tickets** checked.
4. In **Schedule**, write the **Repeat rule**, such as `FREQ=MONTHLY;BYMONTHDAY=1` for the first of each month or `FREQ=WEEKLY;BYDAY=MO` for every Monday, and choose the **First occurrence**, the **Time of day** and the **Time zone**.
5. In **Tickets**, choose the **Account**, and if they differ from the template's, the **Desk**, **Team** and **Assignee**.
6. In **Rules**, say how many days before each occurrence the ticket opens, when the schedule **Ends** (never, on a last day or after a number of occurrences) and what happens **While the previous ticket is open**: open the next one anyway or skip the occurrence.
7. Select **Save**. Edit it again to see the **Next occurrences**.

## What happens

- A few minutes after an occurrence's ticket is due, the ticket opens, with the template's child tickets and checklist. Its subject ends with the occurrence's date.
- Each occurrence opens one ticket at most, even when the site restarts.
- Every occurrence keeps its time of day in the schedule's time zone, also across daylight-saving changes.
- While a schedule is off, its occurrences are not opened later when you turn it back on.
- To open the tickets that are due now without waiting, open the row's menu and select **Open due tickets**.
- **Copy** makes a copy that is off until you turn it on.
