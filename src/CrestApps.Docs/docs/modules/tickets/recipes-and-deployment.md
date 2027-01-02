---
sidebar_label: Recipes and deployment
title: Recipes and deployment
description: "The recipe and deployment steps of the service desk's settings records, the rules they check, and the Help desk starter recipe."
user_manual: user-manual/service-desk/help-desk-starter
---

| Step | Holds |
| --- | --- |
| `TicketStatuses` | Statuses |
| `TicketPriorities` | Priorities |
| `TicketDesks` | Desks, matched by `ItemId` and then by name |
| `TicketViews` | Saved views; a personal view carries its owner's user name (`OwnerUserName`), resolved to the user of the target site, and a view whose owner isn't a user there is refused with that name |
| `TicketBoards` | Boards, matched by `ItemId`, with their columns (`Id`, `Name`, `StatusIds`, `DefaultStatusId`, `Limit`); a personal board carries its owner's user name as a view does. A board whose columns break the rules (no column, a status in two columns, a status that doesn't exist, a default outside its column) is refused with the reason |
| `NewTickets` | New tickets (`Tickets`), created through the ticket service: `Subject` (required), `Body`, `ContentType`, `Desk` and `Priority` by name, `AccountId`, `RequesterName`, `RequesterEmail`, `AssigneeUserName` and `Channel` (default `Import`). Each gets its number, routing and service-level targets, quietly (no e-mail, workflow or webhook); a ticket of the same account with the same subject is left alone, so the step can run again. It only creates: it has no deployment step, as existing tickets travel with the content step |

<YouTube video="service-desk-getting-started" title="Video of moving the setup to another site" start={305} end={337} />

Each has a deployment step, titled **Desks**, **Ticket statuses**, **Ticket priorities**, **Ticket views** and **Ticket boards** on the **Add step** page, and schemas for CrestApps Recipes. A record whose `ItemId` isn't a valid id (26 letters and digits) is refused with its name and id rather than imported under a new id, which would cut the links other records make to it. A status's or priority's color must be a hex color or a color name, in the editor and in a recipe. Tickets themselves are content items and travel with Orchard Core's content step; their entries with the `TimelineEntries` step. The backlog snapshots are history the site records and have no step.

<YouTube video="service-desk-workflows-and-automation" title="Video of adding the service desk to a deployment plan" start={418} end={492} />

With Content Transfer on, the **Open tickets** import target (`Tickets.Ticket`) creates tickets from a CSV or Excel file through the ticket service, quietly (no e-mail, workflow or webhook) and with the `Import` channel, such as the tickets still open in another system. See the [Professional services migration toolkit](../professional-services-migration.md).

## The Help desk starter recipe

The **Help desk starter** recipe sets up weekday business hours, a `Tickets` service-level policy, the Support desk and an IT desk, an `ITRequest` ticket type with an **IT categories** taxonomy (Hardware routed to the IT desk) and conditional questions, and two example workflows that start turned off: one escalates a ticket whose target is breached and says why in a note, the other adds a note when a requester reopens a solved ticket.
