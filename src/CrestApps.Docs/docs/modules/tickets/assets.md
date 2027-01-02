---
sidebar_label: Tickets and assets
title: Tickets and assets
description: "The Tickets Assets feature: tickets linked to the assets they affect, the Assets panel of the ticket page, the Tickets card of the asset page, and the account rule."
user_manual:
  - user-manual/service-desk/ticket-assets
---

| | |
| --- | --- |
| **Feature Name** | Tickets Assets |
| **Feature ID** | `CrestApps.OrchardCore.Tickets.Assets` |
| **Module** | `CrestApps.OrchardCore.Tickets.Assets` |
| **Depends on** | Tickets, Assets |

The feature links a ticket to the [assets](../assets.md) (configuration items) it affects. The link is a ticket link of the kind `AffectsAsset` (`TicketsCmdbConstants.LinkKinds`), made with `ITicketService.LinkAsync`, so it is written on the ticket's timeline and in the shared record links (read from the asset as `AffectedByTicket`).

## Ticket page

The **Assets** panel (`TicketPart_Assets`, sidebar of the `DetailAdmin` display, View assets) lists the assets the ticket affects: each with its warranty (under warranty until, or ended) and up to five other recent tickets that affect it and that the person may view. A person who may edit the ticket picks another asset from the ticket account's assets and the business's own, and removes one (`ticket/{id}/assets/link`, `ticket/{id}/assets/unlink`).

An asset an account owns is shown on, and linked to, only that account's tickets (`TicketAssetPanel.IsVisible`); the server checks it on every link.

## Asset page

The **Tickets** card of an asset's page (a `DisplayDriver<Asset>` for `DetailAdmin`) lists the tickets that affect the asset, newest first, at most 20, each checked with `ITicketAccessService` (a ticket the person may not view is left out).

An asset a ticket affects can't be deleted: the Assets module's record link usage reports the link, and the asset is retired instead.
