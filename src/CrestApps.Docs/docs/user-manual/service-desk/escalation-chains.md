---
sidebar_label: Escalation chains
title: Escalate Tickets Before They Miss Their Targets
description: "Set up a desk's escalation chain: tell the team lead when a target is close, move the ticket to another team or raise its priority when it is missed."
technical_manual:
  - modules/tickets/escalations
---

A desk's escalation chain acts when a ticket's service-level target is close or missed: it tells the team lead, tells other people, moves the ticket to another team, raises its priority or its escalation level. Each step runs once for each target of a ticket.

| | |
| --- | --- |
| **Menu** | **Service desk** → **Escalations** |
| **Permission** | **Manage ticket escalation chains** |
| **Feature** | Tickets; **Notifications** to tell people |

<AskYourAdmin />

## Set up a desk's chain

1. Go to **Service desk** → **Escalations** and select **Add escalation chain**.
2. In **General**, give it a **Name**, choose the **Desk** and leave **Escalate the desk's tickets** checked. A desk has one chain.
3. In **Steps**, select **Add step** and fill it in:
   - **Runs when**: a target reaches its warning point, or a target is missed;
   - **Target**: first response, next response, resolution, or any target;
   - what it does: **Tell the team lead**, **Tell these users**, **Tell these roles**, **Move to team**, **Raise the priority**, **Raise the escalation level**.
   Add more steps the same way; the trash button removes one.
4. Select **Save**.

When targets warn is set on the service-level policy (**Warn at**).

## What happens

- The ticket's timeline shows each step that ran: the changes it made, or that it told people.
- The people told get a notification, under **Service-level targets** in their notification preferences.
- A ticket moved to another team is unassigned, so that team takes it.
- A step runs once per target of a ticket, even when it is told twice.
- Turn the chain off to stop escalating without losing its steps.

A workflow can start when a step runs (**Ticket Escalation Step Run**), for example to post in a chat channel.
