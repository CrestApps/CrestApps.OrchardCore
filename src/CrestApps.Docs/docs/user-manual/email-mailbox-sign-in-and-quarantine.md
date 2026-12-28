---
sidebar_label: Email Sign-In and Quarantine
title: Email Mailbox Sign-In, Notifications and Quarantine
description: "Sign an email address in to its Microsoft 365 or Google mailbox, let the provider tell the site when mail arrives, limit how much one sender can send, and release or dismiss quarantined email."
technical_manual:
  - omnichannel/email-sign-in-and-push
---

An email address's **Email** tab, under **Interaction center**, says how it sends and receives mail. These settings add a sign-in without passwords, faster mail from Microsoft 365 and Gmail, and a limit per sender. Emails held back go to **Email quarantine**.

| Menu | Permission |
| --- | --- |
| **Interaction center** → **Management** → **Email quarantine** | Manage channel endpoints |
| **Interaction center** → email address → **Email** tab | Manage channel endpoints |

<AskYourAdmin />

## Sign in to the mailbox

Microsoft 365 and Google Workspace turn password sign-in off by default. Sign the address in with the mailbox's own account instead:

1. Your administrator registers an app with Microsoft or Google and keeps its client id and secret as a Data Connection.
2. On the address's **Email** tab, under **Mailbox sign-in**, choose **Sign in with** and the **App registration**, and save the address.
3. Choose **Sign in**, and sign in with the mailbox's account at Microsoft or Google.

The tab then shows which mailbox signed in and when. If the sign-in stops working (the consent was taken back or the password changed), the tab says so in red, the mailbox is no longer read, and the people who manage the site's addresses get a notification that links to the address. Choose **Sign in** again to fix it.

## Let Microsoft 365 or Gmail tell the site about new mail

With the address signed in, set **Receive mail by** to **Microsoft 365 notifies the site (Microsoft Graph)** or **Gmail notifies the site (Pub/Sub)**. New mail then arrives within moments of reaching the mailbox, and the mailbox is still checked every 5 minutes in case a notice is lost. Gmail also needs the **Gmail Pub/Sub topic** your administrator set up. **Provider notifications** on the tab shows when the mailbox was last read.

## Limit how much one sender can send

Under **Sender limit**, enter how many emails one sender may send the address in a number of minutes. The emails above the limit go to **Email quarantine** instead of opening conversations or tickets, which stops a loop with another system's autoresponder. Enter 0 to turn the limit off.

## Release or dismiss quarantined email

**Email quarantine** lists the emails held back, with their sender, subject and cause:

- **Sender over the limit**: the sender sent more than the address's limit.
- **Automatic mail**: an out-of-office or other machine-sent email to an address that opens tickets.
- **Refused**: an email the address's ticket desk could not take, with the reason shown (for example, a ticket type that is not set up). Fix the cause, then release it.

Choose **Release** to take the email in as if it had just arrived, or **Dismiss** to drop it. Filter the list by status and cause; held emails are shown first. Quarantined emails are deleted after 30 days.
