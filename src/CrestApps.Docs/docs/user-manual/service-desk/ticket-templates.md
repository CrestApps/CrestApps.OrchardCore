---
sidebar_label: Ticket templates
title: Open Tickets from a Template
description: "Keep a ticket ready to open again, with its fields, checklist and child tickets, and open it with New Ticket > From a Template."
technical_manual:
  - modules/tickets/templates
---

Some requests come back again and again, such as a new starter who needs a laptop, an account and a desk. A ticket template keeps such a ticket ready: its ticket type, category, desk, team, priority, subject, first message, field values, a checklist, the child tickets that go with it, the status it starts in and how long it should take.

| | |
| --- | --- |
| **Menu** | **Service desk** → **Templates**; **New ticket** → **From a template** on the ticket list |
| **Permission** | **Manage ticket templates** to set templates up; opening a ticket from one needs the same rights as **New ticket** |
| **Feature** | Ticket Templates |

<AskYourAdmin />

## Set up a template

1. Go to **Service desk** → **Templates** and select **Add ticket template**.
2. In **General**, give it a **Name**, a **Description** agents read when they choose it, and its **Ticket type**.
3. In **Ticket**, fill in what a ticket from it starts with: **Subject**, **First message**, **Category**, **Desk**, **Team**, **Priority**, **Starting status** and **Estimate (minutes)**. Leave a value empty to take it from the category and the ticket type, as for any new ticket.
4. In **Fields and checklist**, fill in the ticket type's own fields the way a new ticket should start, and the **Checklist**, one item per line. The fields appear once the ticket type is chosen and saved. The checklist goes on each ticket as an internal note.
5. In **Child tickets**, select **Add child ticket** for each child ticket and fill in its **Subject**, **First message**, and if they differ from the ticket's, its **Ticket type**, **Team**, **Priority** and **Estimate**. The trash button removes one.
6. Select **Save**.

## Open a ticket from a template

1. On the ticket list, open **New ticket** and select **From a template**.
2. Choose the template. When there is none yet, the page offers **Add ticket template** to anyone who may set templates up. The ticket type's **New ticket** page opens, filled from the template.
3. Choose the requester, change what you need and select **Create**.

The ticket moves to the template's starting status, gets the checklist as an internal note, and its child tickets are opened, each linked to it as its parent. If a child ticket can't be opened (its desk doesn't take its type, for example), the ticket is still created and a warning says which child was left out.

You can also open a ticket from the template list: open the row's menu and select **New ticket**.

## Good to know

- A template opens tickets of its ticket type only.
- Recurring tickets and a category's fulfilment open tickets from templates too.
- Workflows can start when a template is created, changed or deleted, and the **Create Ticket From Template** task opens a ticket from one.
