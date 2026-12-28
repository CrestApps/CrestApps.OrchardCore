---
sidebar_label: Escalation chains
title: Escalation Chains
description: "Escalation chains per desk: steps started by the warning or breach of a service-level target that tell the team lead, users or roles, move the ticket to a team, raise its priority or escalation level, once per timer."
user_manual: user-manual/service-desk/escalation-chains
---

An escalation chain (`TicketEscalationChain`, part of the Tickets feature) says what a desk does when a ticket's service-level target is close or missed. It is a service desk settings record in the `ServiceDesk` collection (`TicketEscalationChainIndex`), one per desk, with:

| Value | Use |
| --- | --- |
| `DeskId` | The desk whose tickets it escalates. A chain that is on needs one; a desk has one chain |
| `Enabled` | Whether it runs |
| `Steps` | Up to 20 `TicketEscalationStep`s |

A step has an `Id` (given on save, stable across edits), a `Name`, a `Trigger` (`Warning` when a target reaches its warning point, `Breach` when it is missed), an optional `Metric` (`FirstResponse`, `NextResponse`, `Resolution`; empty for any) and its actions:

| Action | What it does |
| --- | --- |
| `NotifyTeamLead` | Tells the members of the ticket's team whose role is Lead or Manager (`ITeamMembershipService`) |
| `NotifyUserIds`, `NotifyRoles` | Tells these users, and the users of these roles (at most 200 a role) |
| `ReassignTeamId` | Moves the ticket to the team, unassigned |
| `RaisePriority` | Raises the priority to the next higher rank |
| `RaiseLevel` | Raises `TicketPart.EscalationLevel` by one |

`TicketEscalationChainHandler` refuses a step that does nothing and a second chain for a desk.

## Running

`TicketEscalationServiceLevelObserver` is an `IServiceLevelObserver` of the Tickets feature: the service-level monitor tells it when a ticket's timer warns or breaches, once per timer, and it calls `ITicketEscalationService.RunAsync(ticketId, timerId, metric, breached)`. For each matching step of the enabled chain of the ticket's desk:

1. The ticket records the key `escalation:{timer}:{chain}:{step}` with `ITicketService.TryMarkOnceAsync`, under the ticket's lock; a key it has already means the step ran for the timer, and nothing is done again.
2. The ticket's changes (team, priority, level) go through `ITicketService.UpdateAsync` with the reason "Escalation step … of …", so the ticket's rules, timeline and observers apply.
3. The people are told through `ITicketEscalationNotifier`, which the Tickets feature implements with Orchard's notifications (notification type **Service-level targets**) when Notifications is on. Someone the same warning or breach was already told to, such as the ticket's assignee or, for an unassigned ticket, its team, isn't told a second time. A step that only tells people writes an internal event on the timeline.
4. `ITicketEscalationObserver.StepRunAsync` is called for each step that ran.

## Pages and permission

**Service desk** → **Escalations** (`Admin/tickets/escalations`) lists the chains on `<admin-list>` with their desk, and has **Add escalation chain**, **Edit**, **Delete** and **Copy** (a copy is off and has no desk). The editor has a **General** card and a **Steps** card whose steps are added and removed with **Add step** and the trash button (the shared `crestapps-repeater`; a chain has 20 steps at most). Every page needs **Manage ticket escalation chains** (`ManageEscalations`, implied by **Manage ticket settings**).

## Workflows, recipes, deployment and data

| Kind | Name |
| --- | --- |
| Workflow events | **Escalation Chain Created**, **Updated**, **Deleted** (input `ChainId`, `Name`, `DeskId`, `Enabled`); **Ticket Escalation Step Run** (input `TicketId`, `ChainId`, `StepId`, `StepName`, `Metric`, `Trigger`, `NotifiedUserIds`) |
| Workflow tasks | **Turn Escalation Chain On or Off** (`SetTicketEscalationChainTask`); **Run Ticket Escalation** (`RunTicketEscalationTask`), which runs the steps a warning or breach starts for a timer, once |
| Recipe step | `TicketEscalationChains` with `Chains`, matched by id; schema for CrestApps Recipes. Step ids travel with the steps |
| Deployment step | **Ticket escalation chains** (`TicketEscalationChainsDeploymentStep`) |
| Data set | `TicketEscalationSteps` in the **Tickets** data source, one row per step, for readers with **Manage ticket escalation chains** |

The ticket workflow tasks also include **Escalate Ticket**, which raises a ticket's level from any workflow.
