---
name: crestapps-board-source
description: >
  Skill for showing a module's records as cards on CrestApps.OrchardCore Boards (CrestApps.OrchardCore.Boards,
  Abstractions and Core), the Kanban boards of statuses: implementing IBoardSource and registering it with
  services.AddBoardSource<T>(kind) in a startup that requires the Boards feature, its statuses (BoardStatus with Group
  and IsFinal), the columns a new board starts with, swimlane fields, transitions, live updates, GetCardsAsync that
  lists only what the viewer may see, GetCardStateAsync and MoveAsync through the module's own transition service, the
  shared and personal board permissions, a DisplayDriver<Board> for the board's filter, IBoardObserver, and
  IBoardFallbackProvider for boards a module kept in an earlier shape. Use this skill whenever the request is to "show
  <records> on a board", "add a Kanban for <records>", "make <records> draggable between statuses" or integrate a
  module with Boards.
license: Apache-2.0
metadata:
  author: CrestApps Team
  version: "1.0"
---

# Showing a module's records on Boards

Boards draws columns of status values and lets people drag cards between them. It never reads another module's
records or writes a status: the module that owns the records registers a **board source**, which lists the cards a
viewer may see and moves a record through the module's own service. Tickets (`TicketBoardSource`) and Projects
(`ProjectTaskBoardSource`) are the reference sources.

## 1. Register the source

Put the source in the module that owns the records, referencing only `CrestApps.OrchardCore.Boards.Abstractions` (never
the Boards module or its Core), in a startup that requires the feature (Projects does this):

```csharp
[RequireFeatures(BoardsConstants.Features.Boards)]
public sealed class BoardsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddBoardSource<ProjectTaskBoardSource>(ProjectsConstants.BoardSource);
    }
}
```

The kind is kept on each board (`Board.Source`) and must equal `IBoardSource.Kind`. Never rename it once boards exist.
When the module can't work without boards, add the Boards feature to its manifest dependencies instead; a dependency
added to a released feature also needs a `NewFeatureDependenciesMigration` so existing sites turn it on.

## 2. The members

| Member | What to return |
| --- | --- |
| `Kind`, `DisplayName`, `BoardsTitle` | The kind, the records' name (*Project tasks*) and the title of the boards list (*Task Boards*) |
| `MenuName` | The admin menu pinned boards go under, or `null` when the boards can't be pinned |
| `FiltersByAssignee` | `true` when records have an assignee, so the page offers **Mine** (`BoardsConstants.Assignees.Me`) and **Unassigned** (`BoardsConstants.Assignees.Unassigned`) in `BoardFilter.Assignee` |
| `ManageSharedPermission`, `ManageOwnPermission` | Who makes shared and personal boards; by default `BoardsPermissions.ManageBoards` and `ManageOwnBoards`. Tickets uses its own permissions |
| `CanViewAsync(user)` | Whether the user may see any record of the module, through the module's own access rule. Opening a board needs no board permission |
| `GetStatusesAsync()` | Every status, in the module's order: `Id` (the stored value), `Name`, `Color`, `Group` (what transitions are keyed by) and `IsFinal` |
| `GetColumnsAsync()` | The columns a new board starts with: `Id`, `Name`, `StatusIds`, `DefaultStatusId` (when the column holds several statuses) and an optional `Limit` |
| `GetSwimlaneFieldsAsync()` | Optional `BoardSwimlaneField(name, displayName)`s a board can split rows by; set `BoardCard.Lane` when `query.Board.SwimlaneField` is one of them |
| `GetTransitionsAsync()` | Optional map of status group to the groups it can reach, so a drag greys out other columns; `null` lets any move be tried. The source still decides every move |
| `GetLiveUpdatesUrlAsync()` | Optional SignalR hub address with a `Subscribe` method that sends `CardsChanged`; `null` makes the page poll every 20 seconds |

## 3. Cards

`GetCardsAsync(BoardCardQuery query, ClaimsPrincipal viewer)` lists one column: records in `query.StatusIds`, narrowed by
the board's filter (`query.Board.Filter`, a JSON object your own driver wrote) and the viewer's (`query.Filter.Search`,
`query.Filter.Assignee`), at most `query.Take` (`BoardsConstants.CardsPerColumn`, 50), with the `Total` of the column.

- Apply the module's own access rule in the query (its scope filter); never load records and filter after.
- A `BoardCard` carries `Id`, `Number`, `Title`, `Url` (`~/Admin/...`), `StatusId`, `StatusName`, `StatusColor`,
  `Group`, `CanMove` (whether this viewer may move it), `UpdatedUtc`, `Tags` and `Meta` (`BoardCardTag(text, icon,
  title, color, variant)`) and `Lane`.
- Return `new BoardCardPage()` when the viewer may see nothing.

`GetCardStateAsync(cardId, viewer)` returns the record's current status, the name messages use and `CanEdit`, or `null`
when the record doesn't exist or the viewer may not see it. Boards uses it to refuse a stale move (the card changed
status since the page loaded).

## 4. Moves

`MoveAsync(BoardSourceMove move, ClaimsPrincipal viewer)` gets the board, the column, the record and the status Boards
chose (the column's only status, its default, or the one the person picked). Check the viewer may change the record,
then call the module's own transition service, which keeps its life cycle, its rules and its audit. Projects:

```csharp
var result = await _tasks.SetStatusAsync(task.ItemId, status, viewer?.Identity?.Name, cancellationToken);

return result.Succeeded
    ? new BoardSourceMoveResult { Card = Card(result.Value, project, canMove: true, lanes: move.Board?.SwimlaneField == ProjectLane) }
    : new BoardSourceMoveResult { Errors = result.Errors };
```

Never write the status field directly. A refused move returns its reasons in `Errors`; Boards shows them and the card
goes back. A column's limit never refuses a move; Boards warns after it.

## 5. The board's filter

A board's `Filter` is the source's own JSON. Add its fields to the board editor with a `DisplayDriver<Board>` in the
same module that returns `null` for boards of other sources (`board.Source != Kind`), and read the same object in
`GetCardsAsync`.

## 6. Hooks

- `IBoardObserver` hears every card moved (`CardMovedAsync`) and every board deleted (`BoardDeletedAsync`).
- `IBoardFallbackProvider` shows the boards a module still keeps in an earlier shape while a resumable step moves them
  to `Board` records; a stored board with the same id wins, and the module forgets its earlier record when
  `BoardDeletedAsync` tells it the board was deleted.

## Pitfalls

- Never return a card the viewer may not see, and never let `MoveAsync` skip the module's own permission check.
- `CanMove` on a card is a hint for the page; `MoveAsync` must check again.
- Status ids are the stored values (`nameof(Status.InProgress)`), not display names.
- Keep the kind constant; renaming it orphans every board of the source.
