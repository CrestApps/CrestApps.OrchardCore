# Tickets Assets

Links tickets to the assets (configuration items) they affect, with the shared record links (link kind `AffectsAsset`,
read from the asset as `AffectedByTicket`).

- The ticket page gets an **Assets** panel: each asset the ticket affects with its warranty and its recent other
  tickets, a picker that searches the ticket account's assets and the business's own (by name, number or serial
  number) and a button to remove one. An asset another account owns is never
  shown on, or linked to, a ticket.
- The asset page gets a **Tickets** card: the tickets that affect the asset, newest first, that the person may view.
- An asset a ticket affects can't be deleted; it is retired instead (the Assets module's record link usage).

See [Tickets and assets](../../CrestApps.Docs/docs/modules/tickets/assets.md) in the Technical Manual and
[Link Tickets to Assets](../../CrestApps.Docs/docs/user-manual/service-desk/ticket-assets.md) in the User Manual.
