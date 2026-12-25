# Boards

Boards of cards in columns: each column holds a set of statuses, and dragging a card to another column moves its record
to that status. Boards owns the board record, its editor, the board page and its script; the module that owns the
records plugs in a board source.

- A module registers an `IBoardSource` with `AddBoardSource<T>(kind)`. The source lists the cards a viewer may see and
  moves a record through its own service; Boards never writes a status itself.
- A board is shared with everybody, with a team, or kept by its owner, and keeps a filter the source reads, a limit per
  column (a move into a full column warns and is never refused) and an optional swimlane field.
- Users pin boards to their admin menu (`IBoardPins`); the source's menu shows them.
- The **Boards** recipe step and deployment step import and export boards, the **Boards** data source lists the boards
  a reader may open, and workflows start when a board is saved, deleted or a card moves, or move a card.

Tickets is the first source (**Service Desk** → **Boards**).

See the [documentation](https://orchardcore.crestapps.com/docs/modules/boards).
