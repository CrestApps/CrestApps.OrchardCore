---
sidebar_label: Marketing
title: Marketing
description: "Marketing: customers' purchases kept per customer, segments of customers by orders, spend, recency and country, email campaigns in Liquid to a segment's customers who accept marketing or to a mailing list's members, sent in batches, with a protected unsubscribe link."
user_manual: user-manual/commerce/marketing
---

| | |
| --- | --- |
| **Feature** | `CrestApps.OrchardCore.Marketing` (Marketing) |
| **Category** | Commerce |
| **Depends on** | Commerce, [E-mail Preferences](consent.md), Customers, [Email Messaging Channel](../omnichannel/email.md), Orders, Orchard Core Liquid, [Outreach](outreach.md), CrestApps Resources |
| **Seams it fills** | `IOrderEventHandler` (Orders) |

<YouTube video="marketing" title="Narrated video overview of Marketing" />

The **Marketing** feature emails the store's customers who accept marketing (`Customer.AcceptsMarketing`). It keeps what each customer has bought, groups customers into segments by it, and sends campaigns to a segment. Admin screens are described in the [User Manual](../user-manual/commerce/marketing.md).

## Customers' purchases

`CustomerPurchases` (collection `Marketing`, its id the customer's) holds `OrderCount`, `TotalSpent` (paid orders less refunds, in the store's currency, converted with `IShopperCurrency`), `FirstOrderUtc`, `LastOrderUtc` and `Country` (the last order's billing or shipping country). `CustomerPurchasesIndex` maps them, with the document id.

- `CustomerPurchasesOrderHandler` calls `CustomerPurchasesService.RecordAsync` when an order is paid or refunded. `OrderIds` and `RefundIds` make it idempotent: an order and a refund count once.
- `MarketingBackgroundTask` (every minute) builds purchases from the orders paid before the feature was on, 200 a run, newest first (`PurchasesBackfill` keeps how far it got).

## Segments

`Segment` (`SegmentIndex`) has a name and `SegmentRules`: `MinOrders`, `MaxOrders`, `MinSpent`, `MaxSpent`, `LastOrderAtLeastDaysAgo` (lapsed buyers), `LastOrderWithinDays`, `FirstOrderWithinDays` and `Country`. Every rule given has to hold, on customers with at least one order. `ICustomerPurchasesStore.ListAsync(rules, now, afterId, take)` pages a segment by document id, so customers counted while a campaign sends come after the cursor.

## Campaigns

`Campaign` (`CampaignIndex`): `Name`, `AudienceKind` (`Segment`, also when empty, or `MailingList`), `SegmentId` or `MailingListId`, `SenderAddress` (the business's e-mail address it is sent from), `Subject` and `Body` with Liquid, `Status` (`Draft`, `Scheduled`, `Sending`, `Sent`, `Canceled`), `ScheduledUtc`, the `Cursor`, and `Sent`, `Skipped` and `Failed` counts.

The Liquid has:

| Value | |
| --- | --- |
| `Customer` | `FirstName`, `LastName`, `Name`, `Email`, `OrderCount`, `TotalSpent`, `LastOrderUtc` (`CampaignCustomer`, registered with Fluid). For a mailing list's member, only the name the member gave and the address. |
| `Recipient` | `Name` and `Email`: the name and address the e-mail goes to, for both audiences (`CampaignRecipient`). |
| `StoreName` | The site's name. |
| `UnsubscribeUrl` | The unsubscribe link of the address the e-mail goes to, on the site's [e-mail preferences page](consent.md). One is added at the end when the body has none. |

Campaigns are sent by the [outreach engine](outreach.md). `MarketingBackgroundTask` starts a scheduled campaign when its time comes, and `CampaignService.StartSendingAsync` hands a sending campaign to the engine as an outreach run (`Campaign.OutreachRunId`): the `MarketingSegment` audience source pages the segment 50 customers at a time from the cursor and skips a customer who isn't `Active`, doesn't accept marketing, or has no email, and the engine asks the consent service (`Email`, as a `Customer`, for the `Marketing` purpose) before each e-mail, so an unsubscribe recorded mid-run, or a "stop all marketing" kept for the address, still stops it; the `MarketingCampaign` renderer renders the Liquid with the address's unsubscribe link, and gives the HTML, its text (made by the shared `EmailHtmlToText`: what a mail client hides is dropped, and links keep their address) and the link to the `Messaging` sender, which sends it as a [messaging broadcast](../omnichannel/messaging-workspace.md#broadcasts-and-templates) is sent (see [Sending through the Email Messaging Channel](#sending-through-the-email-messaging-channel)). The run's counts and cursor are copied back onto the campaign, which becomes `Sent` when the run completes. A batch that keeps failing (for example because the site's `BaseUrl` was removed) fails the run, and the campaign is then `Canceled`. Canceling a campaign stops its run. A campaign that was half sent before the engine resumes at its cursor with its counts.

### Sending to a mailing list

While the [Mailing Lists](mailing-lists.md) feature is on, its Outreach audience provider (`IOutreachAudienceProvider` named `MailingList`) is there, and the campaign editor's **Audience** card shows **Send to** (**The customers of a segment** or **The members of a mailing list**) and a **Mailing list** select with the enabled lists. A campaign to a list hands the engine a run with the `MailingList` audience source and the list in the run's `MailingListId` property: the list's subscribed members, as the list is when each batch goes out, are e-mailed, and the engine still asks the consent service for the `Marketing` purpose. Each e-mail's unsubscribe link has the scope `MailingList:{listId}` (`CampaignService.GetUnsubscribeScope`), so it unsubscribes the person from that list. A test e-mail of such a campaign is rendered as a member with the test address would get it. With the feature off, the editor offers segments only, and a campaign that already goes to a list says so. See [Mailing Lists: Marketing campaigns](mailing-lists.md#marketing-campaigns).

### Sending through the Email Messaging Channel

Campaigns are sent the way the [Email Messaging Channel](../omnichannel/email.md) sends bulk mail, never through Orchard Core's e-mail service on their own, so a campaign and a messaging broadcast share one set of deliverability rules. Marketing depends on the channel's feature (`CrestApps.OrchardCore.Omnichannel.Messaging.Email`). A campaign can't be sent from an address that can't add the one-click `List-Unsubscribe` header (one that sends through the site's **Email** settings): **Send** is refused and the editor says why (`IBulkSendCheck`, `CampaignService.BulkSendProblemAsync`); the AI tool that sends campaigns refuses it too. The address is checked again when a scheduled campaign starts (`CampaignService.StartSendingAsync`), and a campaign whose address can't send bulk mail by then goes back to a draft instead of sending. A site upgraded from before these dependencies gets the Email Messaging Channel, E-mail Preferences, Liquid and Resources turned on once by a migration.

- **Send from.** The campaign editor's **Send from** select lists the business's e-mail addresses (`IOmnichannelChannelEndpointManager`, the addresses with the `Email` capability; `CampaignService.ListSenderAddressesAsync`), and a new campaign starts with the first one. The campaign keeps the address (`Campaign.SenderAddress`). A campaign can't be saved without one, and **Send** refuses an address the site no longer has. Until the business has an e-mail address, `CampaignService.CanSendAsync` is false and the editor says so.
- **The run.** `CampaignService.BuildRun` sets `Sender` to `Messaging`, `Channel` to `Email` and `SenderAddress` to the campaign's address. `MessagingOutreachChannelSender` sends each e-mail through `IMessagingConversationService.SendDirectAsync` as a `Broadcast`, so the address's sending limits, warm-up, pauses and suppression list apply, the one-click `List-Unsubscribe` headers go out on an address that sends over SMTP, and an e-mail the limits hold back waits in the messaging outbox for its turn.
- **The HTML.** The rendered HTML goes out as written (`MessagingOutboundMessage.HtmlBody`): the channel adds no signature and doesn't build its own HTML from the text. The channel makes the text part from the HTML (what a mail client hides is dropped and links keep their address), and the workspace keeps the same text for a contact who has a conversation: both come from the one converter, `EmailHtmlToText` (`CrestApps.OrchardCore.Core.Emails`). The one-click headers point at the campaign's own unsubscribe link (`MessagingOutboundMessage.UnsubscribeUrl`), which stops the campaign's list or all marketing, not at the channel's own link, which stops all email to the address. The outbox keeps the HTML and the link on the message (`OutboundDeliveryState`) until it is sent or has failed for good, so a held or retried e-mail goes out the same.
- **The address it leaves from.** Bulk mail leaves from the address the campaign chose, also to a contact whose conversation is on another of the business's addresses.
- **Counts.** An e-mail the address's limits hold back is accepted, not sent: the sender answers `OutreachSendResult.Queued()`, the run counts it in `Sent` and in `Queued`, and the campaign keeps both (`Campaign.Queued`). The messaging outbox counts what it later does with a campaign's held e-mails under the campaign's run (`MessagingBroadcastQueueOutcomes`, as it does under a broadcast), and `CampaignProgressReader` reads both with the sum broadcasts use (`MessagingBulkSendProgress.From`). So the campaigns list and the campaign's page show a held e-mail as **waiting to go out**, a campaign with e-mails still waiting as **Sending**, and a held e-mail the outbox gave up on as failed. Before a held e-mail goes out, the outbox asks again (`MessagingHeldBulkMailCheck`): it is dropped, and counted as skipped, when the campaign was canceled, or the person stopped marketing or left the list while it waited (`MailingListMembershipRecipientPolicy` checks a list campaign's member). Canceling a campaign so stops the e-mails it had waiting too.

A **Send Test** goes the same way, from the campaign's address, with the `[Test] ` subject prefix. When the address's limits hold it back, the editor says it is queued and goes out when the address has room.

### Editing and previewing the e-mail

The **Email** card edits the body with the shared [e-mail HTML editor](resources.md#e-mail-html-editor) (`EmailHtmlEditor` shape): Orchard Core's Monaco editor in its Liquid language, with HTML and Liquid completion, and a live preview of the e-mail in a sandboxed frame, side by side on a wide screen, with **Desktop** and **Mobile** widths. The preview is rendered by `POST marketing/campaigns/Preview` (`CampaignsAdminController.Preview`, `ManageMarketing`) through `CampaignService.RenderPreviewAsync`, the renderer the e-mails use, for a made-up recipient (Alex Sample, a customer with three orders, or a member of a mailing list), so no real person's details show while a campaign is written. **Preview as**, under the editor, renders it for **Alex Sample** or for **Someone who gave no name** (the `PreviewAs` field posted with the preview, `CampaignService.PreviewAsNoName`, `RenderPreviewAsync(campaign, withoutName: true)`), so a greeting written around a name can be checked for a list member or a guest customer who gave none. Liquid that can't be parsed comes back as errors above the preview.

## Unsubscribing

A campaign e-mail's unsubscribe link opens the site's one [e-mail preferences page](consent.md) (`email-preferences?token=…`), created with `IUnsubscribeLinks` for the address the e-mail goes to and the `AllMarketing` scope (`CampaignService.CreateUnsubscribeUrlAsync`), or, for a campaign to a mailing list, the list's scope, which unsubscribes the list. The page's **Unsubscribe** button, or a mail app's one-click `POST`, records an `Email` opt-out with the `Marketing` purpose: the address's opt-outs keep it (also for an address no customer holds), Customers turns `AcceptsMarketing` off on every customer that holds the address, and Mailing Lists unsubscribes the address from every list. The link needs the site's base URL; without it, a campaign batch fails and is retried, and the run fails if the base URL is still missing. A test e-mail's link is for the test address, so following it never unsubscribes the sample customer.

The links campaigns carried before (`GET` and `POST marketing/unsubscribe?token=`, `UnsubscribeController`, the `MarketingUnsubscribe` shape) keep working until they expire (400 days after they were sent). Their token is the customer id; a `POST` records the customer's opt-out through the consent service with the `Marketing` purpose. It needs no form token, so a mail app's one-click unsubscribe works.

## Admin and permissions

| Screen | Permission | Default roles |
| --- | --- | --- |
| **Commerce** → **Segments** (`SegmentsAdminController`, `marketing/segments`) and **Commerce** → **Campaigns** (`CampaignsAdminController`, `marketing/campaigns`), on Orchard Core's `AdminList` | `ManageMarketing` (**Manage marketing**) | Administrator |

A segment's editor counts its customers and those who accept marketing (up to 10,000). A campaign's editor previews the e-mail as it is written, and its **Send a Test** button shows the address to send a test to, as the segment's first customer would get it. Its action bar has **Send**, **Save Draft** and **Back to Campaigns**, in that order.

## Recipes and deployment

The **Marketing segments and campaigns** deployment step (Commerce category) writes a `MarketingSegments` step, then a `MarketingCampaigns` step, so each campaign's segment is imported first. Both are matched by `ItemId`, so a second run adds nothing, and they are checked the way their editors check them. A campaign to a mailing list carries `"AudienceKind": "MailingList"` and its `MailingListId`, and is imported only while the Mailing Lists feature is on and the list exists.

A recipe never sends email. A campaign is exported without its delivery (status, schedule, cursor and counts), a new campaign always imports as a draft, and a campaign that is scheduled or sending on the site is left as it is.

```json
{
  "steps": [
    {
      "name": "MarketingSegments",
      "Segments": [
        { "ItemId": "4sg00000000000000000000001", "Name": "Lapsed buyers", "Rules": { "MinOrders": 1, "LastOrderAtLeastDaysAgo": 180 } }
      ]
    },
    {
      "name": "MarketingCampaigns",
      "Campaigns": [
        { "ItemId": "4cp00000000000000000000001", "Name": "Win back", "SegmentId": "4sg00000000000000000000001", "Subject": "We miss you", "Body": "Come back for 10% off." }
      ]
    }
  ]
}
```

## Related modules

- [Customers](customers.md): `AcceptsMarketing`.
- [Reports](reports.md#report-subscriptions): scheduled report emails.
- [Product Reviews](reviews.md#review-requests): review requests to buyers who accept marketing.
