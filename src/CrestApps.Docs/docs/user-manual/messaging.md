---
sidebar_label: Messaging Workspace
sidebar_position: 33
title: Messaging Workspace - Inbox, Transfers, Templates and Broadcasts
description: Answer SMS conversations from a shared inbox, claim and transfer them, start new conversations, reuse canned responses, and send broadcasts.
technical_manual:
  - omnichannel/messaging-workspace
  - telephony/telnyx
---

The **Messaging workspace** is a shared inbox for text conversations with customers. Messages sent to a department number land in that queue's shared inbox, where any agent can claim them; messages to an agent's personal number go straight to that agent. Use it when people, not the AI, answer your customers' texts.

| | |
| --- | --- |
| **Menu** | **Messaging** → **Inbox**, **Messaging** → **Broadcasts**, **Messaging** → **Templates** |
| **Permissions** | Use the messaging workspace, plus one of: View your own messaging conversations; View your own and your queues' unclaimed messaging conversations (agents); View all messaging conversations (supervisors). Send group messages (broadcasts); Manage the messaging workspace (templates) |
| **Features** | Omnichannel Messaging Workspace and SMS Messaging Channel |

<AskYourAdmin />

## Before you start (administrator)

<YouTube video="messaging-setup" title="Video of setting up text messages from the features to a test text" />

1. Enable **SMS Messaging Channel** under **Tools** → **Features**. It turns on the Omnichannel Messaging Workspace and everything it needs. Without a channel such as SMS, the inbox has nothing to send or receive on.
2. Set up the SMS provider under **Settings** → **Communication** → **SMS** (see [Phone and SMS setup](telephony-settings.md)). Each enabled provider adds a tab; **Default SMS provider** on the **Providers** tab chooses the one used by numbers that name none. Send a test text from **Tools** → **Testing** → **SMS Test** before your team relies on it.
3. Add each SMS number under **Interaction center** → **Management** → **Omnichannel addresses** with **Text messages (SMS)** ticked (see [Omnichannel addresses](channel-endpoints.md)), then add a **Text messages** entry point under **Interaction center** → **Management** → **Inbound entry points** that sends its texts to an agent or a queue. See [Text entry points](entry-points-and-ivr.md#text-entry-points).
4. Give the roles that staff the inbox the permissions in the table above. The permissions cover every channel; there is no separate permission per channel.

For email, enable **Email Messaging Channel** instead of, or besides, **SMS Messaging Channel**, add an **Email address** under **Omnichannel addresses**, and add an email entry point that sends its mail to an agent or a queue (see the [Email channel](../omnichannel/email.md)).

<YouTube video="messaging-email-setup" title="Video of setting up the email channel from the features to an entry point" />

Your administrator also connects the SMS provider to the site, so that customers' texts and delivery receipts reach the inbox. For Twilio, the address to give Twilio shows as **Webhook URL** on the Twilio tab of **Settings** → **Communication** → **SMS**. The Telnyx tab has the same three parts: an API key, a public key that checks each delivery, and a webhook address (see [Set up SMS](telephony-settings.md#set-up-sms)). The [technical manual](../omnichannel/messaging-workspace.md#setting-up-sms) has the details.

## Work the inbox

<YouTube video="messaging-inbox" title="Video overview of the messaging inbox" />

The video covers why a shared inbox helps, how the page is laid out, and how to open, claim, answer, close, favorite and start conversations.

Email conversations work the same way. This video covers finding, reading, replying to and starting them:

<YouTube video="messaging-email-inbox" title="Video of email conversations in the inbox" />

On an email conversation, the **Channel** filter and the envelope tab pick the email conversations out, each message shows its **Subject**, and **Show quoted text** opens the history a reply quoted. Messages the platform sends by itself, such as an auto-reply, carry an **Automatic message** badge.

<YouTube video="messaging-inbox" title="Video of searching, filtering and answering a conversation" start={83} end={227} />

Open **Messaging** → **Inbox**. The left side lists your customers, most recent first; the right side shows the conversation you open. A customer who wrote on several channels appears only once, with the unread messages of all their channels added together and an icon for each channel they used.

| Control | What it does |
| --- | --- |
| **Search** | Narrows the conversation list. |
| **Filter** (funnel button) | **All conversations**, **My conversations**, **Favorites** or **Unassigned**, each with a count; and a channel filter when you have more than one channel. |
| **More filters** (at the bottom of the filter menu) | Narrows the list to the conversations **Assigned to** one person (supervisors only), owned by one **Queue**, or handed off from one **Campaign**. Each list starts on its empty choice (*Anyone*, *Any queue*, *Any campaign*). **Campaign** lists only the campaigns that run on a messaging channel. Pick from a list and the conversations update at once. The filters you applied show as chips under the buttons, and the funnel button turns blue; click a chip to remove its filter. |
| **Unread only** (envelope button) | Shows only the conversations nobody has read yet, within the filter and channel you picked; the list then says **Unread**. The conversation you open keeps its place in the list while you answer it. Click the button again to see every conversation. |
| **Available** switch | *Accept routed conversations to your inbox.* Only used by queues set to routed distribution: new conversations are given only to agents who are available and have the inbox open. |
| **New conversation** (pencil button) | Starts a conversation with a contact or a number. |

<YouTube video="messaging-inbox-filters" title="Video overview of filtering the messaging inbox: the filter menu, Assigned to, Queue and Campaign, and who sees which filter" />

<YouTube video="messaging-inbox-filters" title="Video of narrowing the list with Assigned to, Queue and Campaign" start={110} end={155} />

Open a conversation to read the thread. At the top:

- The header shows the customer's name and their own number. When the conversation is linked to a contact or a lead, the name opens that record and a **Contact** or **Lead** badge says which it is. **Our number** under the header is the number the conversation runs on.
- **Claim** makes you the owner and removes it from the shared inbox. Replying to a conversation nobody holds claims it for you too. Replying never takes a conversation from an agent who already holds it.
- **Transfer** hands it to a person or back to a queue. See [Transfer a conversation](#transfer-a-conversation).
- **Close** or **Mark spam** finishes it; **Reopen** brings it back.
- The **channel tabs** show one icon per channel. The channel on screen is highlighted. A channel with unread messages carries a red badge with the count. A channel where the customer has an address but no conversation yet opens a new message on that channel. A channel where the customer cannot be reached is greyed out.

This screencast opens the **Unassigned** view, claims a conversation, closes it (a closed conversation shows *This conversation is closed and cannot be replied to*), and reopens it:

<YouTube video="messaging-inbox" title="Video of closing, marking spam and reopening a conversation" start={227} end={258} />

In the composer, type your reply and press **Enter** to send (**Shift+Enter** adds a line). **Insert a canned response...** fills in a [template](#templates). A counter shows the characters left when the channel has a limit. On a wide screen, the side panel on the right (hidden below about 1200 pixels of width) has the **Customer** card, which lists every contact and lead that matches the customer's address, with **View account** for a contact and **View lead** for a lead, or says that none matches. An **AI summary** of the thread appears there only after an AI conversation was handed to a person.

When the AI was handling a customer's texts and hands the conversation to a person, the whole AI conversation is copied into the thread, so you see every message the customer and the AI exchanged, in order.

### Quiet hours

A banner above the composer warns you during the customer's **quiet hours**: outside the queue's business hours, in the customer's local time. It never stops you sending. Without the *Send messages outside business hours* permission, the banner adds *Sending now may reach the contact at an unsociable hour.*

### Know when new work arrives

<YouTube video="messaging-inbox" title="Video of the badges and notices for new messages" start={293} end={321} />

You do not have to keep the inbox open to hear about new work.

- The **Messaging** → **Inbox** menu item shows how many conversations are waiting for you: the unread open conversations assigned to you, plus the unread open conversations nobody has taken yet in the queues you serve. The **Messaging** menu icon turns red while that number is above zero, so a collapsed menu still shows that something is waiting. The number drops as soon as you open the conversation.
- On any other admin page, a notice pops up at the bottom right when a customer writes on a conversation you can see (*New message from* the customer's number), when a conversation is transferred to you, and when one is sent back to a queue you serve. Click the notice to open the conversation. It closes on its own after a few seconds.
- The notices and the count start once you have opened **Messaging** → **Inbox** for the first time, because that first visit ties you to your queues.
- New messages appear in the open conversation as they arrive, and the customer moves to the top of the list. If your connection drops, the conversation catches up within seconds and the list within half a minute.

Browsing other admin pages does not count as being at the inbox: queues set to routed distribution only hand new conversations to agents whose **Inbox** is open.

### Shared pool and routed distribution

<YouTube video="messaging-routing-and-transfers" title="Video of how a queue hands out conversations" start={90} end={131} />

The **Queue distribution** of a text entry point decides who is given a new conversation. With **Shared pool (claim to own)**, every agent of the queue sees it and the first to claim it owns it. With **Routed**, the conversation is pushed to one available agent whose inbox is open and who has the fewest conversations. If that agent does not pick it up within five minutes, it is routed to another agent; after two such re-routes it returns to the shared pool, so it is never lost.

A conversation nobody owns, such as the reply to a text a workflow or a broadcast sent without naming an agent, is not handled by queue distribution. Your administrator can give those to an agent automatically with [routing rules](messaging-routing-rules.md). An agent is picked only while their **Available** switch, on the line under the search box at the right of the tab name, is on and the **Inbox** is open.

<YouTube video="messaging-routing-rules" title="Video overview of messaging routing rules: adding a rule, when it applies, which conversations it takes, who gets it and seeing it work" />

### Send and receive attachments

Each channel accepts its own kinds of files. SMS takes pictures (JPEG, PNG, GIF and WebP), and email takes files of any document or picture format; hover over the attach button to see what the conversation's channel accepts. Anything else is refused.

- **Attach a file** by dragging it onto the conversation, pasting it into the message box, or clicking the attach button beside the channel name. Each file shows above your message; the **×** removes it.
- You can send attachments on their own or with text, up to 10 at a time. On SMS, large photos are shrunk automatically so the carrier accepts them. An animated GIF is never shrunk, because it would lose its animation, so a GIF that is too large is refused.
- Pictures can be sent from Telnyx and Twilio numbers. With any other SMS provider, a message with pictures is not sent at all and shows as failed.
- Files the customer sends appear in the conversation. Click a picture to open it full size in a new tab; any other file downloads. Only people who can open the conversation can see its pictures.
- If a file cannot be shown (for example, a customer sends a document by text message, or a picture larger than 10 MB), the message says *An attachment could not be shown*, and its text is still there.

### Favorites

<YouTube video="messaging-inbox" title="Video of favorites and attachments" start={258} end={293} />

Keep the customers you message most one click away.

- **Add a favorite:** open their conversation and click **Add to favorites** at the top, beside **Transfer**, or on the **Customer** card. The button then reads **Favorite**; click it again to remove them.
- **See your favorites:** click the **star button** beside the filter above the conversation list, or choose **Favorites** in the filter menu, which also shows how many you have. Each favorite shows their latest conversation; one with none yet says *No conversation yet: click to write* and opens a new message. Your favorites also appear in a row above the conversation list, and the list's search narrows them too.

Your favorites are your own, up to 100 customers; other agents do not see them.

### When a message fails

If the provider does not accept a message, it is tried again after 1, 5, 15 and 60 minutes before it is marked failed. A message refused because the customer opted out is marked failed at once, and the contact is marked **Do not SMS**.

## Transfer a conversation

<YouTube video="messaging-routing-and-transfers" title="Video of transferring a conversation to a person and back to a queue" start={131} end={203} />

Transferring keeps the same conversation, so its whole history goes with it. The customer is not told.

1. Click **Transfer**.
2. Choose **A person** and search by name, or **Back to a queue** and pick the queue. **Back to a queue** is offered when Contact Center Work Distribution is on; the conversation goes back to that queue's shared inbox for any member to claim.
3. Add an optional **Note for the recipient** (up to 500 characters). The note stays in the history for other agents; the customer never sees it.
4. Click **Transfer**. The new owner gets a notification on whatever admin page they are on, and the thread shows *Transferred from* the old owner *to* the new one.

Who can transfer and to whom:

- The agent who holds the conversation can transfer it. A supervisor with *View all messaging conversations* can transfer any conversation. A conversation nobody holds must be claimed first, unless a supervisor assigns it directly.
- Only people who can use the messaging workspace are offered, never the person who already holds the conversation, and never you.
- A queue's conversation handed to one of the queue's members stays the queue's. Handed to someone outside the queue, it becomes that person's own conversation.

## Start a new conversation

<YouTube video="messaging-inbox" title="Video of starting a new conversation" start={321} end={357} />

1. Click the **New conversation** (pencil) button.
2. Pick **From**, the number you send from (it decides the channel).
3. In **To**, search for contacts reachable on that channel; add other numbers under **Other**, separated by commas.
4. Write your message and click **Send**.

When **From** is an email address, **New message** also shows a **Subject** line, and **Ctrl+Enter** sends. In a reply box on an email conversation, Enter starts a new line and **Ctrl+Enter** sends.

<YouTube video="messaging-email-inbox" title="Video of starting an email conversation" start={212} end={248} />

One recipient starts a conversation; several each get the message on their own, and a conversation opens when one of them replies. More than one recipient needs the *Send group messages* permission and is sent as a group message in the background.

You can also click the **Send SMS** button beside any phone field on admin pages, such as a contact's phone number. It opens the customer's existing SMS conversation, or a new message when there is none.

## Templates

<YouTube video="messaging-templates-broadcasts" title="Video of creating a message template and inserting it into a reply" start={53} end={108} />

Templates are canned responses agents insert into a reply. Use them for answers you give often, such as your opening hours.

1. Open **Messaging** → **Templates** and click **Add template**.
2. Enter a **Name** agents will recognize and the **Body** text, then click **Save**. Write `{{ Contact.DisplayName }}` where the contact's name goes, such as `Hi {{ Contact.DisplayName }}`; it's filled in when an agent inserts the template. If the placeholders are mistyped, the template isn't saved and the message says what's wrong. **Fill in placeholders** is selected for a new template; to insert braces as they are, clear it. Templates from before placeholders existed have it cleared, so select it to use placeholders in one.

In the inbox, the list **Insert a canned response...** above the message box shows the templates. Pick one and its text fills the message box as a draft, which you can change before you send it. Anyone who can use the messaging workspace can insert a template; adding and changing them needs the **Manage the messaging workspace** permission.

Your administrator can copy templates to another site through a deployment plan.

## Broadcasts

<YouTube video="messaging-templates-broadcasts" title="Video of sending a broadcast" start={108} end={230} />

A broadcast sends the same message to many people; each recipient gets it on their own and cannot see the others. A broadcast opens no conversations: when a recipient replies, a conversation opens in the inbox with the broadcast in it. A recipient who already has a conversation gets the message there, and the conversation stays as it was: it is not reopened, marked read or given to someone else.

1. Open **Messaging** → **Broadcasts** and click **New broadcast**.
2. Enter a **Name**, pick **Send from** (the address decides the channel), choose **Recipients** (search your contacts and leads by name or number; only people with an address on that channel are offered) and add **Additional addresses** for numbers that are not in your contacts (one per line or comma-separated, in international format such as `+12015550123`).
3. Type the **Message**, choose **What the calls and texts are for**, and click **Queue broadcast**.

To look before you send, click **Save as draft** instead. The draft's menu in the list has **Check the calling rules**, which shows how many people can be texted now, later or not at all, and why. Then click **Send**, or **Delete** to throw the draft away.

When **Send from** is an email address, a **Subject** line appears above the **Message**, and the address must send through its own SMTP server so the email can carry the one-click unsubscribe header. People on the [suppression list](#the-email-suppression-list) are never emailed. This video shows a broadcast by email:

<YouTube video="messaging-email-sending-limits-and-suppressions" title="Video of a broadcast by email" start={243} end={293} />

The list shows each broadcast's channel, sending address, status, recipients, and how many messages were sent, queued, failed and skipped. A broadcast starts as **Queued**, because the messages are sent in the background, and becomes **Completed** when every recipient has been handled. A message held back to be sent later, for example because an email address reached its sending limit, is counted as queued rather than sent until it goes out, and the broadcast shows **Sending** until then. **Failed** counts the messages the provider refused; the people who opted out are counted as skipped. A queued broadcast cannot be cancelled, so read it twice before you queue it.

A message the provider does not accept is tried again after 1, 5, 15 and 60 minutes before it counts as failed. Every text asks the [calling rules](administration/calling-rules.md) first: a text that sells only goes to people who agreed to it in writing, waits for the hours where the person is, and never goes to somebody who opted out or is on a do-not-call list. Those who can't be texted are counted as skipped.

## The email suppression list

Nothing is sent to an address on **Interaction center** → **Management** → **Email suppressions**, from any of your email addresses. A row shows the address, why it is there (**Bounced**, **Kept bouncing**, **Spam complaint** or **Added by hand**), since when, and a note. Bounces and complaints add addresses by themselves. **Add an address** suppresses one by hand: enter the **Email address** and a **Note**, and click **Suppress**. **Remove** takes an address off the list so it can be emailed again; do that only when you know the address works. Tick several rows to remove them together. See [Send email at volume](../omnichannel/email.md#send-email-at-volume).

<YouTube video="messaging-email-sending-limits-and-suppressions" title="Video of the email suppression list" start={293} end={355} />

## Keywords customers can send

<YouTube video="messaging-templates-broadcasts" title="Video of the STOP, START and HELP keywords" start={230} end={293} />

The SMS channel always answers these carrier keywords, and a keyword never triggers the entry point's auto-reply.

| Keyword | Also accepted | What happens | Reply the customer gets |
| --- | --- | --- | --- |
| **STOP** | STOPALL, UNSUBSCRIBE, CANCEL, END, QUIT | The conversation is closed, the contact is marked **Do not SMS**, and the customer gets one confirmation. | *You have been unsubscribed and will not receive further messages. Reply START to resubscribe.* |
| **START** | UNSTOP, YES | The customer is opted back in. Only works when they had opted out, so an ordinary "Yes" stays part of the conversation. | *You have been resubscribed and will receive messages again. Reply STOP to unsubscribe.* |
| **HELP** | INFO | The customer gets the help reply. | *Reply STOP to unsubscribe. Message and data rates may apply.* |

Your administrator can change the reply texts.

:::note[About the screencasts]
The inbox and broadcast screencasts fill in replies and broadcasts without sending them; the new-conversation screencast sends a real text.
:::
