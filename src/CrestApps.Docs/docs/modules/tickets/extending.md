---
sidebar_label: Extending Tickets
title: Extending Tickets
description: "Extend Tickets with observers, actions, reply templates and panels on the ticket page, and use the ticket, access and board services."
---

| To | Use |
| --- | --- |
| React to ticket changes | `ITicketObserver` (created, updated, assigned, status changed, replied, merged, deleted, service level) |
| Offer actions on the ticket page | `ITicketActionSource` |
| Offer reply templates in the composer | `ITicketReplyTemplateSource` |
| Add a panel to the ticket page | A `ContentPartDisplayDriver<TicketPart>` or a display driver of the ticket type |
| Read or change tickets | `ITicketService` and `ITicketAccessService`; apply `TicketScopeFilter` to your own ticket queries |
| Read a board or move a card from code | `ITicketBoardService` (the visible boards, `LoadAsync`, `MoveAsync`); add fields to the board editor with a `DisplayDriver<TicketBoard>` |
