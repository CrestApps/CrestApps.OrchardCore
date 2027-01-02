---
sidebar_label: Boards
title: Boards
description: "Boards is the building block for boards of cards in columns: a module registers a board source, and Boards gives it the board records, the editor, the board page with drag and drop, WIP limits, swimlanes, pins, recipes, deployment, a data source and workflows."
user_manual:
  - user-manual/boards
---

The **Boards** module shows records as cards in columns, one column for each set of statuses, and moves a record to another status when its card is dragged to another column. It owns the board record, its editor, the board page and its script; the module that owns the records plugs in a **board source** that lists the cards and moves them. Boards never writes a status itself: every move goes through the source, so the source's own rules (life cycle, approvals, permissions) apply as they do on the record's own page. Tickets is the first source; a module that needs a board (work orders, opportunities, tasks) registers a source instead of writing another board.

| Feature ID | Name | Depends on |
| --- | --- | --- |
| `CrestApps.OrchardCore.Boards` | Boards | Teams, Resources, Users |

The feature adds no admin menu of its own: each source puts its boards where its records are (Tickets keeps **Service desk** → **Boards**). The pages are under `Admin/boards`:

| Page | Address |
| --- | --- |
| The boards of a source | `Admin/boards?source={kind}` |
| New board | `Admin/boards/create?source={kind}` |
| Edit a board | `Admin/boards/edit/{id}` |
| The board | `Admin/board/{id}` (cards from `Admin/board/{id}/data`, moves posted to `Admin/board/{id}/move`) |

## The board record

A `Board` (`Boards.Abstractions`, a catalog record kept in the `Boards` collection and indexed by `BoardIndex`) has:

| Property | |
| --- | --- |
| `Name`, `Description`, `Order` | How it is listed |
| `Source` | The kind of its board source, such as `Ticket` |
| `Columns` | Up to 20 `BoardColumn`s, each a name, a set of status ids (`StatusIds`), the status a card dropped on it gets when it has several (`DefaultStatusId`) and a work-in-progress limit (`Limit`) |
| `Filter` | Which records it shows, as the source reads it (a JSON object; Tickets keeps a `TicketQuery`) |
| `SwimlaneField` | One of the source's swimlane fields, to split each column in rows |
| `OwnerId`, `SharedWithTeamId` | Who it is for: its owner only, a team, or everybody (`Sharing`) |

A status is in one column of a board only. A record in a status that is in no column doesn't show on that board. Opening a board needs no board permission: the source says who may view its records (`CanViewAsync`), and each column lists only the records the viewer may see.

## Add a board source

A source implements `IBoardSource` and is registered with its kind:

```csharp
services.AddBoardSource<WorkOrderBoardSource>("WorkOrder");
```

| Member | |
| --- | --- |
| `Kind`, `DisplayName`, `BoardsTitle`, `MenuName` | The kind, how its records and boards are named, and the menu its pinned boards go under |
| `ManageSharedPermission`, `ManageOwnPermission` | The permissions that make shared and personal boards (by default `ManageBoards` and `ManageOwnBoards`) |
| `FiltersByAssignee` | Whether the board page offers **Mine** and **Unassigned** |
| `CanViewAsync` | Whether a user may open the source's boards at all |
| `GetStatusesAsync`, `GetColumnsAsync` | The statuses in their order (with a `Group` for transitions and `IsFinal`), and the columns a new board starts with |
| `GetSwimlaneFieldsAsync`, `GetTransitionsAsync` | The fields a board can be split in rows by, and which status groups a card can move to (the page greys out the others) |
| `GetLiveUpdatesUrlAsync` | A SignalR hub with a `Subscribe` method that sends `CardsChanged`, or none (the page then loads again every 20 seconds) |
| `GetCardsAsync` | One column's cards as the viewer may see them, at most `BoardsConstants.CardsPerColumn` (50), with the total |
| `GetCardStateAsync` | A card's status now, how messages name it, and whether the viewer may change it |
| `MoveAsync` | Moves the record to the status, through the source's own service |

A card (`BoardCard`) carries its number, title, link, status, `Tags` and `Meta` (badges with an icon, a title and a color), the time it changed and its swimlane. A source adds the fields of its board's filter to the editor with a `DisplayDriver<Board>` that returns nothing for boards of other sources.

## Moving a card

`IBoardService.MoveAsync` checks, in order: the column is still on the board, the card exists for the viewer, the viewer may change it, it is still in the status the board showed (otherwise the move is refused as stale and the page loads again), and the status the column gives it (its only status, its default, the one chosen, or a question when it has several and no default). Then the source moves the record. After a move into a column with a limit, the column is counted again and a warning says when it holds more than its limit; a limit never refuses a move. `IBoardObserver`s are told of every move.

## Pins

Each user may pin boards to their own admin menu. `IBoardPins` keeps them on the user record (`BoardPinsPart`); a source's menu adds the pinned boards it may still show. `BoardOptions.EarlierPinProperties` names user properties pins were kept in before, which are read until the user changes their pins.

## Boards kept somewhere else before

A module whose boards were its own records moves them to `Board` records with a resumable step, and registers an `IBoardFallbackProvider` that shows the boards not moved yet; a stored board wins by id. A board shown by a fallback becomes a stored board when it is first saved, and can't be deleted before it is moved. When a stored board is deleted, `IBoardObserver.BoardDeletedAsync` tells the module, which forgets its earlier record, so neither its step nor its fallback brings the board back.

## Permissions

| Permission | Lets a user |
| --- | --- |
| `ManageBoards` (**Manage shared boards**) | Create, arrange and delete boards shared with everybody or a team, for sources that use the Boards permissions |
| `ManageOwnBoards` (**Manage my own boards**) | Create, arrange and delete their own, personal boards |

A personal board is its owner's alone: nobody else arranges it. A source can use its own permissions instead (Tickets uses **Manage shared ticket boards** and **Manage my own ticket boards**).

## Recipes and deployment

The `Boards` recipe step creates or updates boards, matched by `ItemId`. A personal board names its owner by user name (`OwnerUserName`), as a user id differs from site to site; a board whose owner isn't a user of the site is refused.

```json
{
  "name": "Boards",
  "Boards": [
    {
      "ItemId": "4b2kq9b3x0f7d1m8c6n5p2r4s7",
      "Name": "Support",
      "Source": "Ticket",
      "Filter": { "DeskIds": [ "support" ] },
      "Columns": [
        { "Id": "todo", "Name": "To do", "StatusIds": [ "new" ] },
        { "Id": "waiting", "Name": "Waiting", "StatusIds": [ "pending", "onhold" ], "DefaultStatusId": "pending", "Limit": 10 }
      ]
    }
  ]
}
```

The **Boards** deployment step exports every board in that shape.

## Reports and data pipelines

The **Boards** data source has one data set, **Boards**: a row per board the reader may open (shared with everybody, with one of their teams, or their own), with its source, columns, number of columns, columns with a limit, swimlane field, sharing and the dates it was created and changed. Reading it takes **Manage my own boards**. A pipeline reads new rows by the date the board changed.

## Workflows

| Activity | |
| --- | --- |
| **Board Created**, **Board Updated**, **Board Deleted** (events) | Start when a board is saved or deleted. Input: `BoardId`, `BoardName`, `Source`, `OwnerId`, `SharedWithTeamId`. Each can be narrowed to one source. |
| **Board Card Moved** (event) | Starts after a source moved a card's record. Input as above, plus `CardId`, `CardNumber`, `CardTitle`, `ColumnId`, `ColumnName`, `PreviousStatusId`, `StatusId` and `UserName`. |
| **Move Board Card** (task) | Moves a card to a column (by id or name) as the person the workflow runs for, through the source's rules. Outcomes: **Done**, **Unchanged**, **Failed** (the reason is the last result). |

## The board script

The board page uses the `crestapps-board` script and style of the Resources module (`board.js`, `board.css`). The script works on the JSON of the board's data address (columns with their statuses, cards, transitions, swimlanes) and posts moves; it has no knowledge of any source.
