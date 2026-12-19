---
sidebar_label: E-mail to Tickets
title: Turn E-mail into Tickets
description: "Map a support e-mail address to a desk so mail sent to it opens and continues tickets, and see what happens to each e-mail."
technical_manual:
  - modules/tickets/email
---

Map one of the business's e-mail addresses to a desk, and mail sent to it opens and continues tickets there instead of conversations in the messaging workspace. Answers to the requester then leave from that same address, in the same e-mail thread.

| Menu | Permission |
| --- | --- |
| **Service desk** → **E-mail addresses** | Manage ticket settings |

<AskYourAdmin />

## Before you start

The address must already exist under **Interaction center** with the **Email** capability, and a way to receive mail (a webhook, its mailbox, Microsoft 365 or Gmail). See [Channel endpoints](../channel-endpoints.md) and [Email mailbox sign-in and quarantine](../email-mailbox-sign-in-and-quarantine.md).

## Map an address to a desk

1. Open **Service desk** → **E-mail addresses** and choose **Add e-mail address**.
2. Give it a **Name**, such as *IT support*.
3. Choose the **E-mail address** and the **Desk** new tickets are filed under, and a **Ticket type** if the desk uses another one than the default.
4. Under **Senders**, choose whether **Make a contact of an unknown sender** applies.
5. Keep **Turn this address's mail into tickets** on, and choose **Save**.

## What happens to each e-mail

| The e-mail | What happens |
| --- | --- |
| Starts a new conversation | A new ticket opens, with the sender as its requester |
| Answers one of the ticket's e-mails | It is added to the ticket as the requester's reply |
| Comes from an agent's own address | It is added as the agent's reply (or as an internal note when the receiving mail server could not confirm the sender) |
| Answers a ticket that was closed some time ago | A follow-up ticket opens, linked to the closed one |
| Copies people of the requester's company | They become participants of the ticket; anyone else copied does not |
| Is an automatic reply (an out-of-office, a newsletter) | Nothing opens; the e-mail waits in **Email quarantine** |

An e-mail joins its ticket by the reference at the bottom of the ticket's e-mails, or by the e-mail thread, never by its subject. Two e-mails with the same subject from different people open two tickets.

A sender who is neither a user nor a contact becomes a contact when the address allows it. Otherwise the ticket keeps only their name and address and is marked as from an unverified requester, and the e-mails the requester gets do not repeat what they wrote.

The same happens to an e-mail whose sending domain failed its check (the receiving mail system did not confirm the sender's domain), even when the address is a customer's: anyone can type a customer's address into an e-mail. The ticket is not filed as that customer's, and its **Requester** card warns you that the requester is unverified. Make sure who they are before you act on what they ask.

## Answers to the requester

When you reply on a ticket that came by e-mail, the requester gets your reply from the address they wrote to, in their e-mail thread, with the ticket's reference at the bottom. The acknowledgement and the solved notice go the same way.
