---
sidebar_label: Service Levels
title: Service Levels
description: Set how fast each kind of work must be answered and resolved at each priority, counted in business hours, with a warning before a target is missed.
technical_manual:
  - modules/service-levels
---

A **service level policy** says how long a piece of work may take: how soon it must first be answered and how soon it must be resolved, at each priority. Each policy is for one kind of work, such as work orders. While a record is open, a timer runs for each target, stops while the record waits, and raises a warning before the target is missed and a breach when it is.

| | |
| --- | --- |
| **Menu** | **Content** → **Service Levels** |
| **Permission** | Manage service level policies |
| **Feature** | Service Levels, turned on by the features that use it, such as Work Orders |

<AskYourAdmin />

<YouTube video="service-levels-policies" title="Video overview of service level policies: create, targets, copy and choose a policy for tickets" />

## Create a policy

<YouTube video="service-levels-policies" title="Video of creating a policy: general settings and the targets grid" start={97} end={218} />

1. Go to **Content** → **Service levels** and select **Add policy**. In **Available policy types**, select **Add** on the kind of work the policy is for, such as **Tickets** or **Work orders**.
2. In **General**, enter a **Name** such as *Premium support*.
3. In **Counted on**, choose the business hours schedule the targets are counted in, or **Around the clock** to count every hour. A schedule that is never open can't be chosen: no target could be met. If a schedule in use is later changed so that it never opens, the targets on it count around the clock instead, and a ticket shows **No business hours** by the target and notes it in its history. See [Business Hours Schedules](business-hours-schedules.md).
4. In **Warn at**, enter how much of a target may pass before a warning is raised, such as *80* %.
5. In **Targets**, enter the minutes allowed for each metric at each priority. Leave a cell empty for no target. The **Any other priority** row applies to every priority that has no row of its own.
6. Some kinds of work add their own card. For work orders, **Pause in** chooses the statuses in which the timers stop, such as **On hold**.
7. Select **Save**.

Minutes count in the hours you chose: with a 09:00 to 17:00 schedule, a target of 480 minutes is one working day.

## Fields

| Field | What it does |
| --- | --- |
| **Name** | The name people pick the policy by. Each policy of a kind of work needs its own name. |
| **For** | The kind of work the policy is for. It sets the metrics and priorities of the targets and can't be changed. |
| **Counted on** | The business hours the targets are counted in. Closed hours, weekends and holidays don't count. |
| **Warn at** | How much of a target, in percent, passes before the warning. |
| **Targets** | The minutes allowed for each metric at each priority. For tickets the metrics are **First response**, **Next response** and **Resolution**; for work orders, **Response** and **Resolution**. |

## Edit or delete a policy

<YouTube video="service-levels-policies" title="Video of copying, editing and deleting a policy" start={218} end={257} />

- Select **Edit** to change a policy. Records that already have timers keep their due times until their priority or status changes.
- Select **Delete** to remove a policy. A policy that is still used, for example by a work order type or by timers still running or paused, can't be deleted; the message names what uses it.

A record that is reopened after it was resolved, such as a work order moved back from **Completed** to **In progress**, counts its resolution again from the time it had used, and its warning and breach are raised again if it runs out.

## Warnings and breaches

When a timer has used the **Warn at** share of its target, the target is **due soon**; when it passes the target, it is **breached**. For tickets, a person sees it in four places:

- the **Service levels** card of the ticket: the **Due** badge turns yellow at the warning point and the badge **Past its target** turns red when the target is missed;
- a notification, **A service-level target is due soon** and then **A service-level target was missed**, to the ticket's assignee, or to the members of the team when nobody is assigned;
- the workflow events **Ticket Service Level Warning** and **Ticket Service Level Breached**, and the task **Check Ticket Service Level**, so a workflow can escalate a ticket, add a note or tell a team lead. The Help desk starter recipe includes a workflow that escalates a ticket whose target is breached. See [Ticket workflows](../../modules/tickets/workflows.md);
- the report **Ticket Service Level Compliance** under **Reports** → **Operations**, and the **Service levels** data set in the Report Builder. See [Ticket reports](../service-desk/reports.md).

<YouTube video="service-levels-warnings-and-escalation" title="Video of warnings, notifications, the escalation workflow and the compliance report" />

## See it on a record

A work order shows its **Respond by** and **Resolve by** times, with **Due soon**, **Late**, **Met** or **Missed**, on its page. See [Work Orders](../field-service/work-orders.md).

A ticket shows each target on its **Service levels** card, with **Met**, **Met late**, **Paused**, **Stopped**, **Past its target** or **No business hours**. See [Answer a ticket](../service-desk/answer-a-ticket.md).
