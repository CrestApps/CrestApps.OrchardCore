---
sidebar_label: E-mail to tickets
title: E-mail to tickets
description: "The Tickets E-mail feature: e-mail addresses mapped to desks, threading by signed reference and headers, requesters, agents, follow-ups, participants, automatic mail and answers from the mailbox."
user_manual:
  - user-manual/service-desk/email-to-tickets
---

| | |
| --- | --- |
| **Feature Name** | Tickets E-mail |
| **Feature ID** | `CrestApps.OrchardCore.Tickets.Email` |
| **Module** | `CrestApps.OrchardCore.Tickets.Email` |
| **Depends on** | Tickets, Email Messaging Channel |

The feature turns the mail of the [email channel](../../omnichannel/email.md) into tickets. It never receives mail itself: whatever the address's source (a provider webhook, the raw-MIME webhook, IMAP, [Microsoft Graph or Gmail](../../omnichannel/email-sign-in-and-push.md)), the channel's `IEmailInboundReceiver` commits the email to the durable inbox, and the inbox handler raises `EmailReceived`. Before the messaging workspace takes it, `EmailReceivedMessagingEventHandler` asks each `IEmailInboundConsumer`; `TicketEmailIntake` takes the email when its address is mapped to a desk, and the workspace never sees it.

## E-mail addresses

**Service desk** → **E-mail addresses** (beside **Desks**, permission **Manage ticket settings**) lists the mappings (`TicketEmailAddress`, a ticket settings record in the `ServiceDesk` collection): an Omnichannel address with the Email capability, mapped once; the desk; the ticket type (empty for the default); **Make a contact of an unknown sender**; and whether it is on (off leaves the address's mail to the workspace).

## What an e-mail does

1. **Automatic mail** (the channel flags out-of-office, bounce, list and bulk mail) opens nothing and is never answered: it is quarantined with the cause `AutomaticMail` (holder `Tickets`) in the channel's quarantine. Releasing it takes it in as if a person had written it.
2. **Threading.** The ticket is found by the signed reference the e-mail quotes, `[ref:{ticket id}.{signature}]` (a keyed hash with the tenant's key, `IKeyedHasher`, purpose `Tickets.Email.Reference`, so a reference cannot be made up), then by the `In-Reply-To` and `References` headers against the `Message-ID`s of the ticket's thread (`TicketEmailMessage`). Never by the subject. An id the site gave one of its own e-mails leads to the ticket like the reference does. The id of an e-mail the site received was chosen by its sender, so it leads to the ticket only for somebody the ticket knows (the next points): a customer who replies to their own first message joins their ticket, and a stranger who names that message opens a ticket of their own.
3. **New thread → ticket** on the mapping's desk and type, with channel `Email`, the subject and the reply text (the quoted history is not copied). The requester is the user with the sender's address (one who confirmed it: an account whose address nobody confirmed may name somebody else's), else the Omnichannel contact with it, else a new contact when the mapping makes contacts, else only the sender's name and address with `RequesterUnverified` (whose e-mails never show what they wrote). The account comes from the requester as for any ticket. That holds only when the receiving side vouched for the sender's domain (`EmailMessageMetadata.IsFromDomainAuthenticated`, as for agents below): otherwise anybody could have typed a customer's address, so the ticket names no user or contact, makes no contact, is filed under no account and is `RequesterUnverified`. The ticket page shows agents a warning on the **Requester** card of every unverified requester.
4. **Reply → public reply** from the requester's side (`FromRequester`), the e-mail's `Message-ID` kept on the entry (`Email.MessageId`). Only the ticket's requester (the address on the ticket, or the user or contact it names), its participants and the people of its account write one, each as themselves (`TicketEmailSenders`), and only when the receiving side vouched for the sender's domain (`EmailMessageMetadata.IsFromDomainAuthenticated`). A user counts only with a confirmed address.
5. **Agent's address → agent reply**: a user who may reply on the ticket and is not its requester writes an agent reply, on the same condition: the receiving side vouched for the sender's domain. An agent whose account is disabled or locked out writes none, also when they are the ticket's requester or a participant. An agent's address does not need to be confirmed.
6. **Any other mail that names the ticket → unverified note.** Anybody can type a customer's or an agent's address into From, and anybody may hold the reference of a forwarded e-mail. Such mail becomes an internal note without an author, under the sender's address, whose text starts with "(Unverified sender …)" and which the timeline shows with a warning that says why: the address isn't on the ticket, the check of the sending domain didn't pass, the user is on the ticket or a member of its account but never confirmed the address (**Confirm email** in the list of users fixes that), or the agent's account is disabled or locked out. A note reopens nothing, opens no follow-up, never reaches the requester, adds no copied people, and is not part of the ticket's thread. On a closed ticket, which takes no notes, the mail is quarantined with the cause `Refused`.
7. **Closed beyond the window → follow-up**: the ticket service's own rule turns a public reply from the requester's side to a ticket closed, or solved past the desk's reopen window, into a follow-up ticket; the thread continues on the follow-up.
8. **Copied addresses → participants** only when they are people of the ticket's account: one of its contacts (`IAccountContactFinder`) or a user who is a member of it (`IPartyMembershipService`) and confirmed the address. Anybody else copied is ignored.
9. The e-mail's files are kept on the ticket through Attachments.
10. **Merged tickets.** A reply that names a ticket merged into another one joins the ticket it was merged into (followed up to ten merges). Whoever could write on the merged ticket still can there.
11. **Long e-mails.** A body longer than a ticket entry keeps (`TimelineConstants.MaxBodyLength`, 20,000 characters, while the channel accepts more) is cut there with a note saying the rest was cut; the whole e-mail stays in the channel's inbox.
12. **Refusals.** When the ticket service refuses the e-mail for any other reason, it is quarantined with the cause `Refused` (holder `Tickets`) and the service's reason, never dropped. A ticket that someone else is changing at that moment is not a refusal: the intake throws, and the channel's durable inbox tries the e-mail again later. The inbox handler (`EmailInboundInboxHandler`) lets any handler's failure fail the delivery, which rolls back its writes and is retried with the inbox's back-off.
13. **Retries.** The id of the ticket an e-mail opens is made from the address, the sender and the `Message-ID`. When the site stops after the ticket is saved and before its thread is, the inbox hands the e-mail over again, the ticket is found by that id, and the intake goes on with it instead of opening a second one.

:::warning Use a source that checks the sender's domain
Whether the domain was vouched for comes from the way the address receives its mail. Reading the mailbox (IMAP, Microsoft Graph, Gmail), Amazon SES and SendGrid report the check. An e-mail that a form on the business's own site sent for a visitor never counts as checked, whatever the source: the check was about the business's domain, not about the address the visitor typed, so a new ticket from it has an unverified requester and a reply is a note. **Mailgun, Postmark, the JSON and the raw-MIME webhooks report none**, so on an address that receives through them every reply, a customer's own included, becomes an unverified note, and no reply by e-mail reopens a ticket. See [how the email channel reads the check](../../omnichannel/email.md).
:::

## Answers from the mailbox

`TicketEmailRoute`, an `ITicketRequesterEmailRoute` that `TicketEmailOutbox` asks first, sends the requester e-mails of a ticket that came by e-mail (received, replies, solved, rating) from the address it came to, through the channel's `IEmailDispatcher`, even to a requester with a site account: they wrote by e-mail and read the answer there. Each carries `In-Reply-To` and `References` of the thread's latest e-mail, the requester's own subject for an answer (`Re: …`), and the ticket's signed reference at the end. The site's `Message-ID` is recorded on the thread. A transport that cannot set headers (Orchard Core's e-mail service) still sends the reference.

The address's [deliverability rules](../../omnichannel/email.md) hold for these e-mails, and each send and failure is in its delivery log:

- **Replies** by an agent are a person's e-mails: they are never held back.
- **Notices** (received, solved, rating) are automatic: they have `Auto-Submitted: auto-replied`, and wait while the address is paused or at its hourly or daily limit. The **Send held ticket e-mails** background task (every 5 minutes) sends them once the address may send again; one held for more than a day is dropped.
- **A suppressed or refused requester** gets no e-mail, from the address or from the site's own e-mail service. A reply's entry on the timeline says it was not delivered, and why.
- **An address that cannot send** (no transport, a mail server that is down) leaves the e-mail to the usual way, with the reference added.

## Workflows, data, recipes

| Workflow activity | Kind | What it does |
| --- | --- | --- |
| **Ticket E-mail Address Changed** | Event | A mapping was created, updated or deleted. Input: `MappingId`, `Name`, `AddressId`, `DeskId`, `Enabled`, `Change` |
| **Ticket E-mail Received** | Event | An e-mail opened a ticket or was added to one. Input: `TicketId`, `Number`, `DeskId`, `AddressId`, `Sender`, `Kind` (`NewTicket`, `Reply`, `AgentReply`, `Note`, `FollowUp`) |
| **Set Ticket E-mail Address On or Off** | Task | Turns a mapping on or off by id or name |

The `TicketEmailAddresses` recipe and deployment steps import and export the mappings (matched by id or name), and with Data Pipelines Core on the **Ticket e-mail** data source has the **Ticket e-mail addresses** data set, for users with **Manage ticket settings**.

```json
{
  "name": "TicketEmailAddresses",
  "Addresses": [
    { "Name": "IT support", "AddressId": "<omnichannel address id>", "DeskId": "<desk id>", "CreateContacts": false, "Enabled": true }
  ]
}
```
