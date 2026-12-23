---
sidebar_label: Proposals
title: Proposals
description: Send a client a proposal to sign online, and get the agreement and the first invoice when they do.
technical_manual:
  - modules/proposals
---

A **proposal** is an [estimate](invoicing.md#estimates) your client signs online. When they sign, the site makes the agreement, starts its billing and prepares the first invoice. You enter nothing twice.

| | |
| --- | --- |
| **Menu** | **Commerce** → **Estimates**; **Settings** → **Proposals** |
| **Permission** | Manage estimates and Manage agreements with accounts to write and send one; Issue invoices to choose how the client is charged; Manage the proposal settings |
| **Feature** | Proposals |

<AskYourAdmin />

## Write a proposal

1. Open **Commerce** → **Estimates**, choose **New estimate**, and choose who it is for.
2. Add a **Section heading** line, such as "Monthly care", and under it the lines of the agreement. Set each to **Recurring** and choose how often it is billed.
3. Add what is billed once, such as the onboarding, in another section. It goes on the first invoice.
4. On the **Online signature** card, tick **Send as a proposal to sign online**. Choose the person who signs under **Signed by**, or enter their name and e-mail.
5. On the **Agreement** card, choose the agreement type and change what is different for this client: the start, the term, the included hours, the price of an hour past them, and what happens at the end of the term. What you leave empty comes from the type.
6. Write the **Terms**. Open **Merge fields for the terms** to see what is filled in for you, such as the client's name, the price and the term.
7. Choose **Save and send**, then send it by e-mail, or copy the **Link for the customer**.

The proposal shows the client what each recurring line comes to over the term, with tax. When the agreement starts in the middle of a month, quarter or year, the first and the last one are billed by their days, and the proposal says how.

From then on the proposal doesn't change, whatever you change on the agreement type, the terms template or the settings. To change it, choose **Revise**: the client gets a new link, and the old one stops working.

When the site can't send it, it says why, for example that a merge field is empty or that you may not set how the client is charged. An agreement that is charged automatically can start before today only when you may issue invoices, because the client is charged for those days as soon as they sign.

## What the client sees

The client opens the link on a phone or a computer; no account is needed. They read the proposal, what they agree to in a few lines, and your master agreement when they haven't signed its current version yet. They enter their name, draw or type their signature, tick what they agree to, and choose **Sign**. After that the page offers the signed copies.

A client who signs only one of the two documents finds the other one when they open the link again. The agreement starts once both are signed.

They can also choose **I don't want to sign** and tell you why.

## After they sign

To open an onboarding ticket, or a site for the client, when they sign, see [Automate agreements and payments](automate-agreements-and-payments.md).

The estimate's page has a **Proposal** card with links to the agreement and the first invoice.

- The agreement is active and [billed](../administration/agreement-billing.md) from its start.
- The first invoice is a draft for you to check, unless you ticked **Issue the first invoice when the client signs**. It stays a draft as well when it doesn't come to the amount the client signed; the card says why.
- With **Deduct what the client prepaid** ticked, a prepayment they paid before, such as for an audit, is taken off the first invoice. The proposal shows it.

When something gets in the way, the card shows what. The site tries again by itself, and **Try again now** does it at once. Nothing is made twice.

A signed proposal can't be withdrawn. To end the agreement, cancel the agreement itself.

### When it can't become an agreement

Sometimes nothing can come of a signed proposal, for example because the client never signs the master agreement. If you may manage agreements, open the estimate's page, choose **Close without an agreement** on the **Proposal** card, enter the reason and confirm. The client gets an e-mail with your reason. What they prepaid can be used again, and their signature and signed copy are kept. You can't undo this, and you can't do it once an agreement was made. When only an invoice was made, void or delete that invoice first.

When someone deletes, suspends or cancels the agreement before its billing starts, the proposal is still finished and its first invoice is made. The **Proposal** card then says that nothing is billed for the agreement, and why.

## Renew by a proposal

On an [agreement or its type](../administration/agreements.md), choose **Renew by a proposal the client signs** when the client must sign each new term. When the end comes near, a proposal for the next term is drafted with its new prices. Check it and send it. A line whose quantity is counted, such as devices, shows today's count and goes on being counted for each period. The agreement is renewed when the client signs, and ends when they don't.

To make it earlier, open the agreement and choose **Create the renewal proposal**.

## Settings

Open **Settings** → **Proposals**:

- **Master agreement**: the waiver document each client signs with their first proposal. Write it under **Content** → **Waivers** first. For business clients it must allow signing for someone else. When you publish a new version that must be signed again, clients sign it with their next proposal.
- **Send renewal proposals by themselves**: sends them as soon as they are drafted. One that somebody changed always waits for you. When the site can't send one, the account manager (the owner on the client's account team) is notified and told why, and someone sends it by hand:
  - The agreement has ended and the client is charged automatically: someone who may issue invoices sends it.
  - The signer has no e-mail address: send it, and give them the link.
  - Sending the e-mail failed: send it again.

## Reminders

With [Follow-ups](../administration/follow-ups.md) on, clients who haven't signed are reminded by e-mail after 2, 5 and 10 days. A client who signed the proposal but not the master agreement is reminded of that one. Change the days, or turn it off, under **Settings** → **Follow-ups**, kind **Unsigned proposal**.
