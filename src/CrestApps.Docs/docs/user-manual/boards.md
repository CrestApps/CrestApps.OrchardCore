---
sidebar_label: Boards
title: Boards
description: "Work records as cards in columns: drag a card to change its status, make and share boards, set column limits, split columns in rows, and pin the boards you use to your menu."
technical_manual:
  - modules/boards
---

A board shows records, such as tickets, as cards in columns, one column for each stage of the work. Dragging a card to another column changes the record's status, with the same rules as changing it on the record's own page. A board shows only the records you may already see, whoever made it.

| | |
| --- | --- |
| **Menu** | Where the records are: for tickets, **Service desk** → **Boards** |
| **Permission** | The right to view the records to open a board; a shared-boards permission to make boards for everybody or a team, and an own-boards permission to make your own (for tickets: **Manage shared ticket boards** and **Manage my own ticket boards**) |
| **Feature** | Boards (turned on with the module that uses it, such as Tickets) |

<AskYourAdmin />

## Work on a board

Open a board from its list, or from your menu if you pinned it.

- **Drag a card** to another column to change its status. When the column holds several statuses and has no default, you're asked which one.
- To move a card without dragging (with the keyboard, or on a phone), select **⋮** on the card and choose the status.
- If the move isn't allowed, the card goes back and the board says why. If someone changed the record while you had the board open, the board loads again and shows it as it is now.
- A column's count turns red when it holds more cards than its limit. You can still move a card into it; the board tells you the column is over its limit.
- A column shows at most 50 cards, with how many there are in all.
- The board keeps up by itself: when someone changes a record elsewhere, its card moves.

## Make a board

1. Open the list of boards and select **Add board**.
2. Enter a **Name** and, if you want, a **Description** and a **Position** (lower comes first in the list of boards).
3. Choose **Who it is for**: only you, a team, or everybody. Sharing a board needs the shared-boards permission.
4. Choose which records it shows, if the kind of record has such choices (for tickets: desks, teams, ticket types, whose tickets and the order of the cards).
5. Shape the **Columns**. A new board starts with suggested columns. Rename columns, tick the statuses each one holds (a status can be in one column only), choose what a card dropped on a column with several statuses gets, and set a limit if you want. Add columns with **Add column**, remove them with the bin, and drag the handle or use the arrows to put them in order.
6. If you want, choose **Swimlanes** to split each column in rows, for example by priority.
7. Select **Save**.

Records in a status that is in no column don't show on that board. To change a board later, open it and select **Edit board**. A shared board can be changed by anyone with the shared-boards permission; a personal board only by you.

## Pin a board to your menu

To open a board you use often straight from the menu, select **Pin to menu** on the board, or in the list of boards. It then shows in your menu only, under the menu of its records, in the order you pinned your boards. Select **Unpin** to take it off.
