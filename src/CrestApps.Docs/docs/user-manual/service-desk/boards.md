---
sidebar_label: Boards
title: Boards
description: "Work tickets as cards in columns, one for each stage of the work: drag a card to change its status, make and share boards, and pin the ones you use to your menu."
technical_manual:
  - modules/tickets/boards
  - modules/boards
---

A board shows tickets as cards in columns, one column for each stage of the work, such as **New**, **Open**, **Pending** and **Solved**. A board shows only the tickets you may already see, whoever made it.

Watch the short video of reading a board, moving cards and building a board for a team, then follow the steps below.

<YouTube video="service-desk-boards" title="Narrated video of ticket boards" />

| | |
| --- | --- |
| **Menu** | **Service desk** → **Boards** |
| **Permission** | A view permission on a desk to open a board; **Manage shared ticket boards** to make boards for everybody or a team; **Manage my own ticket boards** to make your own |
| **Feature** | Tickets |

<AskYourAdmin />

## Work tickets on a board

<YouTube video="service-desk-boards" title="Video of reading a board and moving cards" start={107} end={206} />

Go to **Service desk** → **Boards** and open a board.

- **Drag a card** to another column to change the ticket's status. When the column holds several statuses and has no default, you're asked which one.
- To move a card without dragging (with the keyboard, or on a phone), select **⋮** on the card and choose the status.
- If the move isn't allowed, for example because the ticket is closed or waiting for approval, the card goes back and the board says why.
- Search by number or subject, or show only **My tickets** or **Unassigned tickets**. The board keeps up by itself: when someone changes a ticket's status elsewhere, its card moves at once with **SignalR** on (see [SignalR](../../modules/signalr.md)), and otherwise within 20 seconds.
- A card shows its status only in a column that holds several statuses, and leaves out its desk on a board that shows one desk.
- A column's count turns red when it holds more tickets than its limit. You can still move a card into it; the board tells you the column is over its limit. A column shows at most 50 cards, with how many there are in all.

A new site starts with a **Service desk** board, with a column for each kind of status.

## Make a board

<YouTube video="service-desk-boards" title="Video of changing the columns of a board and building a board for a team" start={206} end={345} />

1. Go to **Service desk** → **Boards** and select **Add board**.
2. Enter a **Name** and, if you want, a **Description** and a **Position** (lower comes first in the list of boards).
3. Choose **Who it is for**: **Only me**, **A team**, or **Everybody who works on tickets**. Sharing a board needs **Manage shared ticket boards**; with **Manage my own ticket boards** you can keep boards for yourself.
4. Under **Which tickets it shows**, choose desks, teams and ticket types to keep the board to, say, IT; leave them empty to show everything you may see. Choose whose tickets (**Assigned to**) and the order of the cards (**Cards in order of**).
5. Shape the **Columns**. A new board starts with a column per status category. Rename columns, tick the statuses each one holds (a status can be in one column only), choose what a card dropped on a column with several statuses gets (**Ask which status**, or one of them), and set a limit if you want. Add columns with **Add column**, remove them with the bin, and drag the handle or use the arrows to put them in order.
6. If you want, choose under **Swimlanes** to split each column in rows by **Priority**, **Assignee** or **Team**.
7. Select **Save**.

Tickets in a status that is in no column don't show on that board.

To change a board later, open it and select **Edit board**. A board you share can be changed by anyone with **Manage shared ticket boards**; a personal board only by you.

## Pin a board to your menu

<YouTube video="service-desk-boards" title="Video of pinning a board and deleting one" start={345} end={372} />

To open a board you use often straight from the menu, select **Pin to menu** on the board, or in the **Boards** list. It then shows under **Service desk**, after **Boards**, in your menu only, in the order you pinned your boards. Select **Unpin** to take it off.
