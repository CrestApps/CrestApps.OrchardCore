---
sidebar_label: Boards
title: Boards
description: "Ticket boards: boards of the Boards building block whose cards are tickets. Columns of statuses, moving a card to change a ticket's status, which tickets a board shows, live updates, pins, the earlier ticket boards and the board permissions."
user_manual: user-manual/service-desk/boards
---

Ticket boards are boards of the [Boards](../boards.md) building block whose source is tickets: Tickets registers `TicketBoardSource` with the kind `Ticket`, and Boards keeps the board records, the editor and the board page. **Service desk** → **Boards** opens `Admin/boards?source=Ticket`, and a board is at `Admin/board/{id}`. The addresses ticket boards had before (`Admin/tickets/boards`, `Admin/tickets/board/{id}` and the others) send the browser on to the same page of Boards.

Each column holds one or more ticket statuses, such as a **Pending** column for **Waiting for the requester** and **Waiting for a third party**; a status is in one column of a board only, and tickets in a status that is in no column don't show on that board. Dragging a card to another column (or choosing **Move** on the card, for the keyboard and touch screens) sets the ticket's status: to the column's only status, to its **default** when it has several, or to the one the agent picks when it has several and no default. A column can have a limit; the header turns red when the column holds more, a move into it says so, and moves are never refused for it. The cards can be split in rows by **Priority**, **Assignee** or **Team**.

<YouTube video="service-desk-boards" title="Narrated video of ticket boards" />

## What a board shows

A ticket board keeps a `TicketQuery` as its filter (desks, teams, ticket types, assignee and the order of the cards; the columns decide the statuses), edited in the **Which tickets it shows** card. Whoever opens it sees only the tickets their desk scope covers: `TicketBoardSource.GetCardsAsync` runs one query per column through `ITicketAccessService.ApplyScopeAsync`, at most 50 cards a column with the column's total. A card shows the ticket's number, subject, status, priority, when it is due (or that it is past its target), requester, assignee, team, and its desk when the board spans desks. With SignalR on, `TicketBoardNotifier` (a ticket observer) pings the open boards through `TicketBoardHub` (client method `CardsChanged`) once a change is saved: one ping per request, carrying nothing about the ticket; each board reloads what its reader may see, and only users with a desk view scope may join. A board that isn't connected loads again every 20 seconds while it is visible. Its search and **My tickets** / **Unassigned tickets** filter stay in the address.

## Moving a card

A move goes through `IBoardService.MoveAsync`, which asks the ticket source: the user needs the Edit permission on the ticket's desk, the ticket must still be in the status the board showed (otherwise the move is refused and the board reloads), and the status is set by `ITicketService.UpdateAsync` with the reason "Moved on the board X" on the timeline, so the life cycle, approval holds, observers, e-mails and workflows apply as on the ticket page. A refusal comes back with the ticket service's reason and the card goes back; a closed ticket's card can't be dragged, and the board greys out the columns the ticket's life cycle can't reach.

## Permissions

| Permission | Lets a user |
| --- | --- |
| `ManageTicketBoards` (**Manage shared ticket boards**) | Create, arrange and delete boards shared with everybody or a team |
| `ManageOwnTicketBoards` (**Manage my own ticket boards**) | Create, arrange and delete their own, personal boards |

Opening a board needs no board permission, only the right to view tickets on some desk. Nobody arranges another user's personal board. Deleting a status doesn't touch boards: a column skips statuses that no longer exist, and its editor drops them. The feature adds a **Service desk** board of the Boards building block, with a column per status category (closed left out), to a site that has none.

## Pinned boards

Each user may pin boards to their own admin menu (**Pin to menu** on the board and in the **Boards** list). Boards keeps the pins on the user record, and `TicketsAdminMenu` adds each pinned ticket board the user may still see under **Service desk**, after **Boards**, in the order pinned. Pins made before ticket boards moved to Boards are read until the user changes their pins.

## The earlier ticket boards

Before Boards, the service desk kept its boards as `TicketBoard` records. Tickets now depends on Boards, and a migration turns Boards on for a site that had Tickets on. Another migration asks for the resumable step `Tickets.BoardsToBoards`, which copies each earlier board to a board of tickets with the same id (so links and pins keep working), then checks every earlier board against its copy and writes the result to the log. Until every board checks out, the earlier boards not copied yet still show. Running the step again changes nothing. A board deleted meanwhile takes its earlier record with it, so it doesn't come back. A new site has no earlier boards and doesn't run the step.

The `TicketBoards` recipe step still brings ticket boards in, with their `Query`, as boards of tickets; the **Ticket boards** deployment step exports them in that shape.
