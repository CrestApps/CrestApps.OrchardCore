---
sidebar_label: Changes
title: Manage Changes
description: "Plan a change to your systems, score its risk, get your change advisory board's approval, and schedule, carry out and review it."
technical_manual:
  - modules/tickets/changes
---

A change is a ticket that plans a change to your systems or a customer's, such as a firewall update. It says why and how, scores its risk, waits for the approval of your change advisory board (CAB) and shows on the change calendar.

| | |
| --- | --- |
| **Menu** | **Service desk** → **Changes**, **Change calendar** |
| **Permission** | Manage changes to move changes; View changes to see the list and the calendar |
| **Feature** | Tickets Changes; Calendars for the change calendar |

<AskYourAdmin />

## Kinds of change

| Type | What happens when it is submitted |
| --- | --- |
| **Normal** | It waits for every stage of its CAB to approve it, then you schedule it. |
| **Standard** | A routine change made from a template. It is pre-approved and scheduled at once. |
| **Emergency** | It can't wait: it is being carried out at once, and the CAB approves it afterwards. It closes once they decided. |

## Open a change

1. Go to **Service desk** → **Changes** and choose **New change**.
2. Enter the subject and what is asked, as for any ticket.
3. In the **Change** card, choose its type and write its reason, impact, implementation plan, back-out plan and test plan.
4. Enter the **Planned start** and **Planned end**, in your site's time zone.
5. Answer the risk questions.
6. Select **Publish**. The change is a draft.

On the change's page, link the assets it changes in the **Assets** panel (see [Link Tickets to Assets](./ticket-assets.md)).

## Move a change

The **Change** panel on the change's page shows its state, risk, window and approval, and a button for each next step:

| Button | Does |
| --- | --- |
| **Submit** | Scores the risk and sends the change on: to its CAB, or straight to scheduled or to being carried out. |
| **Schedule** | Puts an approved change in its planned window. |
| **Start** | Marks that the work began. |
| **Mark implemented** or **Back out** | Marks that the work is done, or that it failed and was undone. |
| **Review** and **Close** | Review the result, then close the change. |

The **Approval** line links to the approval page, where CAB members approve or reject the change. A rejected change can only be closed.

If another change is planned at the same time on one of the same assets, the panel warns you and links to it.

## Standard changes

To keep a routine change as a template, write it as a **Standard** change and tick **Standard change template** before submitting. Templates are listed under **Service desk** → **Changes** → **Standard changes**; **Use template** makes a new change from one, ready to plan and submit.

## The change calendar

**Service desk** → **Change calendar** shows every change that is planned or under way in its window.

## Set up the CAB and the risk questions

- **The CAB.** Under **Approvals** → **Policies**, add a policy of the **Change** type. In **Change conditions**, choose the change types and risks it approves. Add a stage for each group that must approve, with **Members of the team** and your CAB's team. See [Approvals](../finance/approvals.md).
- **The risk questions.** Under **Settings** → **Service desk**, the **Change risk** card lists the questions (**Add question**), the points each answer adds (**Add points**), and the scores from which a change is of medium, high or critical risk.
