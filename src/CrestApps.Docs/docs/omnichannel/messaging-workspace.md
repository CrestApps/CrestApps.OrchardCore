---
sidebar_label: Messaging Workspace
sidebar_position: 4
title: Omnichannel Messaging Workspace
description: A human-operated, channel-agnostic messaging inbox for Orchard Core. SMS and email ship as channels; WhatsApp, Messenger and others plug in as further channel features.
user_manual:
  - user-manual/messaging
  - user-manual/entry-points-and-ivr
  - user-manual/channel-endpoints
  - user-manual/messaging-routing-rules
---

| | |
| --- | --- |
| **Feature Name** | Omnichannel Messaging Workspace |
| **Feature ID** | `CrestApps.OrchardCore.Omnichannel.Messaging` |
| **Channel features** | `CrestApps.OrchardCore.Omnichannel.Messaging.Sms` (SMS Messaging Channel), `CrestApps.OrchardCore.Omnichannel.Messaging.Email` (Email Messaging Channel) |
| **Optional add-on** | `CrestApps.OrchardCore.Omnichannel.Messaging.RoutedDistribution` |
| **Category** | Contact Center |
| **Admin menu** | **Messaging** |

<YouTube video="messaging-inbox" title="Video overview of the messaging inbox" />

The video shows how agents open, claim, answer, close, favorite and start conversations in the inbox.

The **Messaging Workspace** is a **human-operated** inbox for every non-voice channel. Agents use one screen to send and receive on any channel for the same customer. Picture a list of customers on the left and the selected customer's conversation on the right, with a row of channel icons above it. Switching icons keeps the same view; it only changes which channel messages are read from and sent to.

The workspace itself carries **no channel**. Each channel is a separate feature that plugs into it:

| Channel | Feature | Status |
| --- | --- | --- |
| SMS | **SMS Messaging Channel** (`CrestApps.OrchardCore.Omnichannel.Messaging.Sms`) | Available |
| Email | **Email Messaging Channel** (`CrestApps.OrchardCore.Omnichannel.Messaging.Email`), see [Email](email.md) | Available |
| WhatsApp, Facebook Messenger, Telegram, … | Future channel features | Build one with the channel contract below |

It is the human counterpart to [SMS Automation](sms.md), which lets an **AI agent** carry an SMS conversation on its own. Both can run on the same numbers. An automated activity handles a conversation until it hands off, and from then on the workspace owns the thread.

For the agent's step-by-step guide with screencasts (claiming, transferring, attachments, favorites, templates, broadcasts and the carrier keywords), see [Messaging](../user-manual/messaging.md) in the User Manual. This page covers how the workspace is built, set up, configured and extended.

## The workspace

The screens are described in the [User Manual](../user-manual/messaging.md). What matters behind them:

- **Customer-centric list.** The inbox lists customers, not conversations. A customer who wrote on several channels appears once, with the unread counts of all their channels summed and an icon per channel. The list filters by *All*, *Mine* or *Unassigned*, and by channel when more than one channel feature is enabled. The **Unread only** toggle (the `unread=true` route value) narrows any of them, and their counts, to the conversations whose `IsRead` flag is off, the same rule as the **Messaging** menu count; the open customer keeps their row after the thread marks them read.
- **More Filters.** The filter menu's **More filters** opens three lists that narrow the inbox, and its tab counts, further. **Assigned to** (`agent=`, an agent profile id) lists the conversations a person holds, by the same rule as `MessagingConversation.GetHolderAgentId()`; only a viewer with `ViewAllConversations` gets it. **Queue** (`queue=`) lists the conversations owned by one queue: every enabled queue for a supervisor, the queues they serve for an agent. **Campaign** (`campaign=`) lists the conversations handed off from a campaign that runs on a messaging channel. These filters only narrow what the viewer may already see; the applied ones show as chips under the toolbar, each with a button that removes it.
- **Channel tabs.** One tab per enabled channel above the open conversation. Switching tabs keeps the view and only changes which channel messages are read from and sent to. A tab's unread badge also counts the customer's new messages that arrive while the agent is scrolled up or on another browser tab, and clears once the agent is back at the bottom of the conversation. A channel where the customer has an address but no conversation opens the composer on that channel; a channel where the customer cannot be reached is disabled.
- **Attachments follow the channel.** The composer offers exactly the formats in the channel's `Capabilities.Attachments` and the server refuses anything else (see [Adding a channel](#adding-a-channel) and [Pictures (MMS)](#pictures-mms)).
- **Favorites** are stored per agent, up to 100 customers each (`MessagingFavorites.MaxFavorites`); starring a customer changes nothing for anyone else.
- **New message.** One recipient starts a conversation. Several recipients need `SendGroupMessages` and are queued as a group message, sent in the background to each recipient on their own, with a conversation opening when one of them replies; a channel without broadcast support refuses more than one recipient. A group message is bulk mail, so on e-mail it is refused from an address that can't add the one-click `List-Unsubscribe` header (one that sends through the site's **Email** settings).
- **Ownership.** Claim, transfer, close, spam and reopen behave the same on every channel. Replying to a conversation nobody holds claims it, under the same rules as **Claim**; replying never takes a conversation from the agent who holds it.
- **Transfer rules.** A transfer keeps the same conversation and history and does not notify the customer; the optional note (up to 500 characters) is recorded in the history only.
  - The holder may transfer it, and so may a supervisor with `ViewAllMessagingConversations`. A conversation nobody holds is claimed first; a supervisor can assign it directly.
  - **Back to a queue** is offered only when Contact Center Work Distribution is enabled.
  - Only users with `UseMessagingWorkspace` are offered as recipients, never the current holder and never the requester.
  - A queue's conversation handed to one of its members stays the queue's; handed to someone outside the queue, it becomes that person's own conversation, since they could not open it otherwise.
  - The recipient's list picks the conversation up at once and the sender's list drops it. The thread records *Transferred from A to B*.
- **Broadcasts.** One message to many recipients, each getting it on their own (not a group chat), on any channel whose capabilities support broadcasts. See [Broadcasts and templates](#broadcasts-and-templates).
- **Available toggle.** An agent with an agent profile has an **Available** switch above the customer list. When a queue's entry point uses **Routed** distribution, conversations are pushed only to agents who are available with their inbox open.
- **Real time.** New messages, delivery receipts and assignment changes are pushed over the workspace's own SignalR hub. A new message for the open conversation is appended, one for the same customer on another channel badges that channel's tab, and any new message moves its customer to the top of the list with its unread count. If a push is missed (a dropped connection), the open conversation catches up within seconds and the customer list within half a minute on its own.
- **Notifications on every admin page.** On any admin page other than the inbox, a notice appears when a customer writes on a conversation the user can see, when a conversation is transferred to them, and when one is sent back to a queue they serve.
- **Menu count.** **Messaging** → **Inbox** shows the unread open conversations assigned to the user, plus the unread open conversations nobody has taken yet in the queues they serve (in every queue, for a supervisor with `ViewAllMessagingConversations`). The parent **Messaging** item carries no number; its icon turns red while the count is above zero.

<YouTube video="messaging-inbox-filters" title="Video overview of filtering the messaging inbox: the filter menu, Assigned to, Queue and Campaign, and who sees which filter" />

Only users with `UseMessagingWorkspace` get the notices and the count. Unless they can view all conversations, that starts once they have opened the workspace for the first time: that visit creates their agent profile, which is what ties them to their queues. Listening from another admin page never counts as being at the workspace: routed distribution only pushes conversations to agents whose **Inbox** is open, so an agent who is merely browsing other pages is not handed new work. The standalone soft phone page shows no notices.

Every notification the server sends is logged at the `Information` level (delivery receipts at `Debug`) with the event, the conversation and the groups it went to, so a missing notice can be traced. A notification with no one to go to, and a hub connection that can reach no group, are logged as warnings. A message on a conversation that no route assigned to an agent or queue goes only to users with `ViewAllMessagingConversations`; the log says so when that happens.

## Enable the features

1. Go to **Tools** → **Features**.
2. Enable **SMS Messaging Channel**. This also enables the **Omnichannel Messaging Workspace** and everything it needs (Channel Endpoints, Contact Center Agent Services, Provider Webhook Inbox, SignalR, Orchard Core SMS).
3. Optionally enable **Omnichannel Messaging Routed Distribution** to push department conversations to the least-loaded available agent. This needs Contact Center Work Distribution.
4. Optionally add [routing rules](#routing-rules) at **Messaging** → **Routing rules** to assign conversations nobody owns, such as the ones a workflow starts, to agents. They are part of the workspace; it enables the Teams feature they pick through.

Enabling the workspace on its own gives you the inbox with nothing to send or receive on. That is expected: channels come from channel features.

### Dependencies (and why they are minimal)

| Dependency | Why |
| --- | --- |
| **Omnichannel Channel Endpoints** | Every address you send from (an SMS number today; a mailbox or WhatsApp number later) is a [channel endpoint](management.md#omnichannel-address). It carries the provider. |
| **Contact Center Inbound Entry Points** | Where each number's messages go is set on the [inbound entry point](../user-manual/entry-points-and-ivr.md#text-entry-points) that answers it for the channel, with opening hours and auto-replies. Entry points route to a queue or an agent, so this brings Contact Center Work Distribution's queues and the agents with it. |
| **Contact Center Agent Services** (dependency-only) | Operators are Contact Center **agent profiles**. A bare profile is created automatically the first time a permitted user opens the workspace, so no Contact Center administration is required. |
| **Orchard Core SignalR** | The workspace's own real-time hub. |
| **Provider Webhook Inbox** *(SMS channel only)* | The durable inbox that inbound provider deliveries are committed to before they are processed, so a retried delivery is de-duplicated and none is lost. |
| **Orchard Core SMS** *(SMS channel only)* | The SMS provider abstraction and the tenant default provider. |

The workspace does **not** require Contact Center Voice, and it does not pull in the Omnichannel Management CRM.

## Setting up SMS

<YouTube video="messaging-setup" title="Video of setting up text messages from the features to a test text" />

1. **Configure an SMS provider.** Enable at least one, for example [Telnyx SMS](../telephony/telnyx.md#telnyx-sms) or Twilio, and pick the tenant **default provider** at **Settings** → **Communication** → **SMS**.
2. **Add your numbers as SMS channel endpoints** in **Interaction center** → **Management** → **Omnichannel addresses** (see [Omnichannel Addresses](../user-manual/channel-endpoints.md)). Each SMS endpoint can pin the **provider** that owns the number; leave it empty to use the tenant default.
3. **Add a Text messages entry point** for the numbers under **Interaction center** → **Management** → **Inbound entry points**. It routes to an agent (personal number) or a queue (department number), chooses **Shared pool** or **Routed** queue distribution, and can send an auto-reply (at most once a day per conversation) and a closed auto-reply. The fields are described in [Text entry points](../user-manual/entry-points-and-ivr.md#text-entry-points).
4. **Grant the permissions** below to the roles that staff the inbox.
5. **Point the provider webhook at Orchard Core** so inbound messages and delivery receipts arrive. Telnyx SMS maps `api/telnyx/webhook/sms` (see the [Telnyx SMS webhook](../telephony/telnyx.md#telnyx-sms)). The Twilio inbound webhook, `api/twilio/webhook/sms`, is mapped by this channel whenever Orchard Core's Twilio SMS feature is on, so the workspace receives Twilio texts without the AI features. Its full address shows as **Webhook URL** on the Twilio tab of **Settings** → **Communication** → **SMS**.
6. Open **Messaging** → **Inbox**.

A **Send SMS** button appears beside phone-number fields on admin pages. It opens the customer's existing SMS conversation, or the composer when there is none.

### SMS compliance

The SMS channel applies the carrier keywords, whatever the workspace is doing:

| Keyword | Synonyms | What happens | Default reply |
| --- | --- | --- | --- |
| **STOP** | STOPALL, UNSUBSCRIBE, CANCEL, END, QUIT | Closes the conversation, sets the contact's **Do not SMS** flag and sends one confirmation. When no contact holds the number, the opt-out is recorded against the number (`ContactAddressOptOut`), and every SMS send path (the workspace, auto-replies, broadcasts, automation and re-engagement) refuses that number until it texts START. | *You have been unsubscribed and will not receive further messages. Reply START to resubscribe.* |
| **START** | UNSTOP, YES | Reverses an opt-out and confirms. It is ignored when the contact is not opted out, so an ordinary "Yes" stays part of the conversation. | *You have been resubscribed and will receive messages again. Reply STOP to unsubscribe.* |
| **HELP** | INFO | Answers with the help reply. | *Reply STOP to unsubscribe. Message and data rates may apply.* |

The message is trimmed, trailing punctuation (`. ! ? , ; :`) is removed, and the rest is compared without regard to case. An opt-out errs on the side of the person texting: a message opts out when it is an opt-out keyword or its first word is one, so "STOP", "stop." and "STOP please" all opt out, while "stopping by" and "please stop" do not. HELP and START must be the whole message, so "help me find my order" is an ordinary reply. SMS automation uses the same policy (`OmnichannelSmsComplianceHelper`), so a text means the same thing on both paths.

A keyword silences the entry point's auto-reply for that message. Replies can be customised under the `CrestApps:Omnichannel:Messaging:Sms:KeywordReplies` configuration section (`StopMessage`, `HelpMessage`, `StartMessage`).

SMS also observes **quiet hours**: outside the destination queue's business hours, in the contact's local time, the conversation shows a banner above the composer. The banner is a warning only; it never blocks sending. The `SendMessagesDuringQuietHours` permission only changes how the banner looks: without it, the banner adds that sending now may reach the contact at an unsociable hour.

### Outbound retries

An outbound message the provider does not accept is queued and retried after 1, 5, 15, and 60 minutes — five attempts in all — before it is marked failed. A refusal because the recipient opted out is never retried.

Some providers manage opt-outs themselves (Twilio's opt-out management on toll-free numbers and Messaging Services, Telnyx's STOP handling): they confirm the opt-out to the customer and refuse any further message to them, including the workspace's own STOP confirmation. That refusal is expected and is logged as information, not as a warning. Whenever a provider refuses a message because the recipient opted out, the contact is marked **Do not SMS** and the message is marked failed at once rather than retried.

### Pictures (MMS)

The SMS channel carries pictures in both directions: JPEG, PNG, GIF and WebP, up to 10 per message. A file is accepted as a picture only when its contents are one of those formats, whatever its name or the type the browser reports; anything else, including documents, is refused on SMS.

**Sending.** Carriers refuse picture messages much over 1 MB, so the composer shrinks larger photos to fit before sending: each picture gets its share of that budget, and a still picture is redrawn smaller as a JPEG until it fits. An animated GIF is never redrawn, because that would lose the animation, so a GIF over its share is refused. A picture message is sent through a provider that can carry pictures:

- **Telnyx** sends the pictures with the message.
- **Twilio** numbers send pictures through the workspace's own Twilio sender, which uses the account in **Settings** → **Communication** → **SMS** (OrchardCore's Twilio provider sends text only).
- Any other provider refuses a message with pictures rather than delivering the text alone, and the message is marked failed without retries.

The provider downloads each picture from the site, so the site must be reachable from the internet. The link is built from the **Base URL** in **Settings** → **General**, or from the address of the current request when no base URL is set. Messages retried later in the background, and messages sent from a site reached only by a local or internal address, need the base URL set to the public address. The links are signed, name nothing but the picture, and expire after `AttachmentLinkLifetimeHours` (72 by default); a retried message gets fresh ones. The information-level log line *Built a public picture link on (host)* shows which address the provider was given.

**Receiving.** When a customer sends a picture, the workspace copies it from the provider as the message arrives, because providers only keep it for a while. A picture over `MaxInboundAttachmentBytes` (10 MB by default), a file that is not a supported picture, or one the provider refuses to hand over is not kept; the thread then says an attachment could not be shown, and the text of the message is kept either way. Pictures sent to a Twilio number are downloaded with the tenant's Twilio credentials, so an account that requires authentication for media works as well. Each copied or skipped item is logged at the `Information` or `Warning` level with the provider's message id.

**Storage.** Pictures are kept in the tenant's own `App_Data` folder (`MessagingAttachments`), encrypted with the tenant's data protection keys, never in the public media library. To keep them across redeployments, enable [Azure Blob Storage](./messaging-azure-blob-storage.md). In the workspace they are only shown to someone who may open the conversation they belong to.

## Hand-off from an automated conversation

While an automated (AI) activity is handling a contact on an endpoint, the workspace leaves that contact's messages to the automated agent, even when a workspace conversation for them already exists. When the automated agent hands off, the whole automated transcript is copied into the conversation, so the agent inherits every message, in order, each exactly once. Customer messages keep the provider's message id, which is how a message the thread already holds, or a provider's redelivery of one, is recognised and not recorded again. Threads written before this behaviour are shown with such duplicates collapsed. This works the same on every messaging channel.

The conversation also records the activity's campaign (`MessagingConversation.CampaignId`, indexed), which is what the inbox's **Campaign** filter reads. A later handoff from another campaign moves the conversation to that campaign. Conversations handed off before version 7 of the messaging migration have no campaign recorded.

## Routing rules

<YouTube video="messaging-routing-rules" title="Video overview of messaging routing rules: adding a rule, when it applies, which conversations it takes, who gets it and seeing it work" />

A conversation nobody owns waits in the inbox until someone claims it. That includes every conversation a workflow's **Send Text Message** task or a broadcast starts without naming an agent: when the contact replies, the reply lands in a conversation that belongs to nobody, and a lead can go cold before anyone notices. **Routing rules** give such conversations to an agent automatically.

Routing rules are part of the messaging workspace and work on every messaging channel: a rule's **Channels** condition picks channels, and leaving it empty takes them all, so a channel added later, such as email or WhatsApp, is routed by the same rules. Manage them at **Messaging** → **Routing rules** (permission `ManageMessagingRoutingRules`). Enabled rules are tried from the lowest **Order** up. The first rule that applies and finds an agent assigns the conversation; a rule that applies but finds nobody passes it to the next rule, and a conversation no rule assigns stays where it is, exactly as without rules. A conversation that already has an agent, or is a person's own, is never touched.

### When a rule applies

| Moment | What it covers |
| --- | --- |
| **A contact replies to a conversation nobody owns** | A reply on an open (or closed) conversation that is unassigned or waiting in a queue's shared pool: the conversations workflows and broadcasts start, and the shared-pool queue's waiting threads. On by default. |
| **A contact starts a new conversation** | A first message on a number whose entry point sends it to a queue or to nobody. A number whose entry point names one agent keeps going to that agent. On by default. |
| **A workflow or broadcast starts a conversation without an agent** | The conversation is assigned as soon as the message is sent, before the contact replies. Off by default, because most texts a workflow sends are never answered. |
| **A contact's message is still waiting for a person** | Every minute, the rule is tried again on conversations nobody owns whose contact wrote last and has waited for the **Wait** in minutes (5 by default). A conversation that found no agent available when the contact wrote goes to one as soon as one is. On by default. |

A rule can also be limited to some **channels**, **business numbers**, **queues** (the queue that owns the conversation or, for a new one, the queue its entry point sends it to) and **campaigns**. An empty list takes every value.

### Who gets the conversation

| Agents | Who they are |
| --- | --- |
| **Agents signed in to a queue** | The agents signed in to the queue now, whatever their presence (available, on a call or on a break), but not those who are offline. |
| **Every agent who works a queue** | Every agent allowed to take the queue's work, signed in or not. |
| **Members of teams** | The members of the chosen [teams](../modules/teams.md) and of the teams under them, on the current day. |
| **Users in roles** | The users in the chosen roles. |
| **Specific users** | The users you pick. |

For the two queue choices, leave **Queue** empty to use the conversation's own queue, and the queue's required skills apply as they do for calls. A conversation that belongs to no queue, such as one a workflow or a power dialer started, has no own queue, so a rule with **Queue** empty reads the agents of any queue for it (signed in to any queue, or entitled to any queue), without a queue's required skills; name the queue to limit the rule to one queue's agents. Only users with a Contact Center agent profile can get conversations; a profile is created the first time a user opens the workspace. By default a rule only picks agents **available for messaging** and **skips agents at their conversation limit**, where each live call counts as several conversations (`VoiceCapacityWeight`, 3 by default). An agent is available for messaging when two things are true: the **Available** switch at the top of their inbox is on, and their workspace has checked in recently, so the inbox is open in a browser. The switch is stored on the agent profile (`MessagingAgentAvailability`) and is on until the agent turns it off, so no setup is needed; being signed in to the soft phone does not count, because a pushed conversation is only visible in the inbox. Clear **Only agents available for messaging** on a rule to give conversations to agents who are not in the inbox. For the field-by-field guide to the editor, see [Messaging routing rules](../user-manual/messaging-routing-rules.md) in the User Manual.

### How an agent is picked

| Pick | The agent |
| --- | --- |
| **Round robin** | Who was given a conversation by a routing rule longest ago, so conversations go around the agents in turn. Ties go to the agent with fewer open conversations. |
| **Fewest open conversations** | Who holds the fewest open conversations. |
| **Least busy** | Who has the least work, counting open conversations and live calls. |

The pick goes through the [Teams](../modules/teams.md) assignment service, the same round robin and least-loaded rules tickets and other work use. The round robin's turn is kept in the tenant's distributed cache, so it is shared by every server when the cache is (Redis), and starts over when the cache is cleared.

### What the assignment does

The conversation is assigned to the agent, who is notified as with any routed conversation, and its thread shows *Assigned to (agent) by the routing rule (name)*. A conversation that belongs to a queue stays the queue's, so supervisors still find it under the department, and when **Omnichannel Messaging Routed Distribution** is on, a conversation the agent does not open within the pickup grace window goes back to the queue as a routed one would. A conversation that belongs to no queue becomes the agent's own.

### Exporting and importing routing rules

Rules travel through the **Messaging routing rules** deployment step and the `MessagingRoutingRules` recipe step, matched by `ItemId`.

```json
{
  "steps": [
    {
      "name": "MessagingRoutingRules",
      "Rules": [
        {
          "ItemId": "4rr00000000000000000000001",
          "DisplayText": "Lead replies to the sales team",
          "Order": 10,
          "Triggers": "ContactReplied, Waiting",
          "WaitingMinutes": 5,
          "Channels": [ "sms" ],
          "CandidateSource": "QueueSignedIn",
          "CandidateQueueId": "sales-queue-id",
          "Strategy": "RoundRobin"
        }
      ]
    }
  ]
}
```

## Permissions

| Permission | Display name | Grants |
| --- | --- | --- |
| `UseMessagingWorkspace` | Use the messaging workspace | Open the workspace. Which conversations it shows is decided by the three permissions below. |
| `ViewOwnMessagingConversations` | View your own messaging conversations | Work your own conversations: the ones assigned to you, and the ones sent to an endpoint you own that no colleague has claimed. |
| `ViewQueueMessagingConversations` | View your own and your queues' unclaimed messaging conversations | Also read, claim and answer the conversations nobody has claimed yet in the queues you serve, as far as your agent entitlements allow. |
| `ViewAllMessagingConversations` | View all messaging conversations | Every conversation (supervisors), including the ones colleagues have claimed and the ones no route gave to an agent or a queue, and transfer any of them. The holder of a conversation can transfer it without this. |
| `SendGroupMessages` | Send group messages | Send broadcasts and multi-recipient messages. |
| `SendMessagesDuringQuietHours` | Send messages outside business hours | Changes the quiet-hours banner to a plain notice without the unsociable-hour warning. Sending is never blocked, with or without it. |
| `ManageMessaging` | Manage the messaging workspace | Manage templates (**Messaging** → **Templates**). |
| `ManageMessagingRoutingRules` | Manage messaging routing rules | Manage the routing rules (**Messaging** → **Routing rules**). Given to the **Administrator** and **Supervisor** roles. |

The three conversation permissions narrow like Orchard Core's **View all content** and **View own content**: `ViewAllMessagingConversations` includes the queue permission, which includes the own permission. A conversation is always authorized against `ViewAllMessagingConversations`; for anybody who does not hold it, an authorization handler grants the conversations that are theirs through the narrower permissions. An agent never sees a conversation a colleague has claimed. None of the other permissions implies another. By default the **Agent** role gets `UseMessagingWorkspace` and `ViewQueueMessagingConversations`, and the **Supervisor** role gets `UseMessagingWorkspace`, `ViewAllMessagingConversations`, `SendGroupMessages`, `SendMessagesDuringQuietHours` and `ManageMessaging`. A role given `ViewOwnMessagingConversations` instead of the queue permission sees only its users' own conversations, which suits people who text from their own number and serve no queue.

Permissions apply to every channel; there is no per-channel permission. Where a number's messages go is edited on its entry point, under **Interaction center** → **Management** → **Inbound entry points**, which requires the **Manage Contact Center queues** permission.

## Broadcasts and templates

**Messaging** → **Templates** (requires `ManageMessaging`) lists the canned responses agents insert from the composer. Each template has a **Name** and a **Body**. The body may hold Liquid placeholders, filled in by `IMessageTemplateRenderer` when the template is offered: the workspace passes the conversation's contact as `{{ Contact.DisplayName }}`. Placeholders render with restricted Liquid, which reads only what the template is given, never the request or the site, and a body whose placeholders don't parse is refused when it is saved or imported. Placeholders are filled in only when **Fill in placeholders** (`FillsPlaceholders`) is on, which the editor sets for new templates; templates written before placeholders existed don't have it and are inserted exactly as written, braces included. Dates show in the site's time zone and culture (`date`, `format_date`, `local`), `t` localizes a text, and a filter that isn't available is refused on save. A template also has a `Scope`: empty for the messaging workspace, or a kind of work another module registers with `AddMessageTemplateScope(name, title)`; the editor shows **Used for** once a scope is registered or the template has one, a scope this site doesn't register (from another site's recipe) is kept, and the workspace offers only the templates without one.

**Messaging** → **Broadcasts** (requires `SendGroupMessages`) lists sent broadcasts with their channel, sending address, status, recipient, sent, queued and failed counts. A new broadcast names a sending channel endpoint (which decides the channel), contacts reachable on that channel and any additional addresses, and the message. **Send to** can name an audience instead of the recipients, such as a [mailing list](../modules/mailing-lists.md#email-channel-broadcasts): an Outreach audience provider (`IOutreachAudienceProvider`) lists its audiences, the broadcast keeps `AudienceProvider` and `AudienceId`, and its run reads the audience as each batch goes out. A broadcast to an audience is bulk mail, so the sending address must pass every `IBulkSendCheck` (an email address must be able to add the `List-Unsubscribe` header). It is queued and sent in the background by the [outreach engine](../modules/outreach.md), 50 recipients per batch; each recipient gets the message on their own and cannot see the others, recipients who opted out of the channel are skipped (`SkippedCount`), and a queued broadcast cannot be cancelled. The messages open no conversation: a recipient who already has a conversation on the channel gets the message in it, without it being reopened, marked read or given to someone else, and anyone else gets a conversation when they reply, with the broadcast in it. A message the channel refuses for good to someone who has no conversation is not kept. A message the channel holds back (an email address at its sending limit, a provider briefly unreachable) counts as queued (`QueuedCount`), not sent, until the outbox sends it or gives up on it, and the broadcast shows **Sending** until then. The broadcast keeps its recipient list and shows the run's progress (`OutreachRunId`); a broadcast that was half sent before the engine never sends again to the recipients it had processed, carries its sent and failed counts over, and sends to every recipient it had not reached. A number listed more than once is sent to once. The step-by-step guide is in [Templates](../user-manual/messaging.md#templates) and [Broadcasts](../user-manual/messaging.md#broadcasts) in the User Manual.

### Exporting and importing templates

Templates travel between environments through the **Messaging templates** deployment step and the `OmnichannelMessageTemplate` recipe step. An imported template keeps its identifier, and every template needs a name and a body.

```json
{
  "steps": [
    {
      "name": "OmnichannelMessageTemplate",
      "Templates": [
        {
          "ItemId": "2hb7c4x9m1q6z3v8k5r0t2n7y",
          "Name": "Opening hours",
          "Body": "We are open Monday to Friday, 8am to 6pm."
        }
      ]
    }
  ]
}
```

Conversations do not travel: they are the workspace's record of what was said. Where a number's messages go travels with its entry point through the `ContactCenterEntryPoint` deployment step.

### Exporting and importing broadcasts

Broadcasts travel through the **Messaging broadcasts** deployment step and the `MessagingBroadcasts` recipe step, as drafts. The export leaves out a broadcast's delivery (its status, the recipients already sent to and the counts), and the import never queues a message: a new broadcast is always a draft, and a broadcast that is queued or sent on the site is left as it is, so replaying a plan never messages anyone again. A broadcast keeps its identifier, so a second run adds nothing. Recipients are personal data: add the step to a plan only to move them to a site you trust.

```json
{
  "steps": [
    {
      "name": "MessagingBroadcasts",
      "Broadcasts": [
        {
          "ItemId": "4bc00000000000000000000001",
          "Name": "Holiday hours",
          "Channel": "sms",
          "ServiceAddress": "+12025550100",
          "Body": "We close at noon on Friday.",
          "Recipients": [ "+12025550101", "+12025550102" ]
        }
      ]
    }
  ]
}
```

A broadcast to an audience names it instead of `Recipients`, with `"AudienceProvider": "MailingList"` and the list's id as `AudienceId`.

## Configuration

| Section | Settings |
| --- | --- |
| `CrestApps:Omnichannel:Messaging` | `InboxPageSize`, `ConversationLockTimeoutSeconds`, `ConversationLockExpirationSeconds`, `OutboxBatchSize`, `MaxMessagesPerPassPerEndpoint`, `MaxInboundAttachmentBytes`, `MaxInboundAttachments`, `AttachmentLinkLifetimeHours` |
| `CrestApps:Omnichannel:Messaging:RoutedDistribution` | Routed (push) distribution tunables |
| `CrestApps:Omnichannel:Messaging:Sms:KeywordReplies` | `StopMessage`, `HelpMessage`, `StartMessage` |

## Adding a channel

A channel is a feature that implements `IMessagingChannel` (in `CrestApps.OrchardCore.Omnichannel.Messaging.Core`) and registers it:

```csharp
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddMessagingChannel<WhatsAppMessagingChannel>();

        // Let tenants tick WhatsApp on the phone numbers they own.
        services.AddOmnichannelAddressCapability(OmnichannelAddressTypes.PhoneNumber, "WhatsApp", capability =>
        {
            capability.DisplayName = S["WhatsApp"];
        });
    }
}
```

The channel answers only what differs between channels:

| Member | Purpose |
| --- | --- |
| `Name`, `DisplayName`, `IconCssClass`, `Order` | Identity. `Name` is stored on every conversation, message and endpoint of the channel, so it must never change. |
| `Capabilities` | Subject line, media, delivery receipts, broadcasts, quiet hours, maximum body length. The composer and services adapt to them: a channel with `SupportsSubject` gets a subject line in the composer and on broadcasts, and the subject is kept on each message (`message.GetSubject()`). |
| `NormalizeAddress`, `FormatAddress`, `IsValidAddress` | How an address is stored, shown and validated. The normalized address is the conversation key. |
| `SendAsync` | Hand one outbound message to the provider serving the sending endpoint. |
| `IsOptedOut`, `GetContactAddresses`, `FindContactIdsAsync`, `SearchContactIdsByAddressAsync` | How a CRM contact is reached, recognised and opted out on the channel. |

Inbound traffic reaches the workspace when the channel's receiver (a webhook, an event handler) calls `IMessagingInboundProcessor.ProcessAsync` with a normalized `OmnichannelMessage` whose `Channel` is the channel's name. The workspace then finds or creates the conversation, routes it, starts the first-response clock, stores the message and notifies the inbox. Rules that belong to one channel only (as the carrier keywords belong to SMS) go in an `IMessagingInboundHandler`. Delivery receipts go to `IMessagingConversationService.ApplyDeliveryReceiptAsync`, naming the channel.

A channel that carries files lists them in `Capabilities.Attachments`: the `Formats` it accepts (from the shared `FileFormats` of [Attachments](../modules/attachments.md), such as `Images` or `Documents`, or its own `FileFormat`), `MaxCount`, `MaxTotalBytes`, and `ShrinkImagesToFit` when its carriers cap the message size. The composer then offers exactly those formats, the server refuses anything else, and `SendAsync` receives a signed public link to each file in `MessagingOutboundMessage.MediaUrls`. A format with a signature is matched by the file's bytes; one without (plain text) by its extension, and it is only ever served as a download. Only pictures are shown inline. On the way in, the receiver puts the provider's media links on `OmnichannelMessage.MediaReferences`, and the workspace copies the ones the channel carries into its own store. A provider that serves media only to its own account registers an `IMessagingMediaRequestAuthenticator` to sign those downloads. For SMS, a provider sends pictures by implementing `ISmsMediaDispatchProvider`, or, when its `ISmsProvider` cannot be changed, through an `ISmsMediaSender` registered under the provider's name.

A channel that embeds files in the message itself, as email does, sets `Attachments.DeliveredAsLinks` to `false`: `SendAsync` then gets the files in `MessagingOutboundMessage.Attachments` to read from the attachment store, and no public link is created. Each outbound message also says which conversation it belongs to (`ConversationId`), which inbound message it answers when known (`ReplyTo`), and why it is sent (`Purpose`: a reply, an auto-reply, a broadcast, an automated turn or outreach), so a channel can thread replies and mark bulk or automatic mail. Channel-specific data on a message (email's headers, for example) goes in the message's entity properties with `Put<T>()`, not in new `OmnichannelMessage` properties.

Everything else — routing, ownership, SLA, templates, broadcasts, retries, AI hand-off, permissions and the UI — is shared, so a new channel gets all of it without writing any. That includes its endpoints: the workspace stores every messaging channel's endpoint address in the channel's normalized form (so inbound traffic matches it), validates it with the channel's `IsValidAddress`, and adds the inbound-routing editor to it.

A step-by-step build guide for AI agents and developers — contracts, wiring and the files to update — lives in the repository at `.agents/skills/crestapps-messaging-channel`.

## Upgrading from the SMS Portal

The SMS-only **SMS Portal** feature (`CrestApps.OrchardCore.Omnichannel.Sms.Portal`) has been replaced by the workspace and the SMS channel. To move a tenant across:

1. Enable **SMS Messaging Channel**. The old feature no longer exists, so it drops off the tenant on its own.
2. The first time the workspace is enabled, its migration imports what the portal stored: conversations (with their message history, which already lives in the shared message store), templates, broadcasts, the inbound routing of each SMS endpoint (which then becomes a text entry point), and the portal permissions granted to roles (each role gets the workspace permission that replaces it).
3. Update any appsettings entries: `CrestApps:Sms:Workspace` is now `CrestApps:Omnichannel:Messaging`, `CrestApps:Sms:RoutedDistribution` is now `CrestApps:Omnichannel:Messaging:RoutedDistribution`, and `CrestApps:Sms:Portal:KeywordReplies` is now `CrestApps:Omnichannel:Messaging:Sms:KeywordReplies`.
4. Agents turn their **Available** toggle back on. The routed-assignment availability was stored under the portal's name and is not carried over.
