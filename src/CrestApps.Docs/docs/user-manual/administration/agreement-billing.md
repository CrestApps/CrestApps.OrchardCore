---
sidebar_label: Agreement Billing
title: Agreement Billing
description: Invoice agreements on their own, charge them automatically or collect them by hand, and see what is missing.
technical_manual:
  - modules/agreements-invoicing
---

**Agreement Billing** makes the invoices of your [agreements](agreements.md): their recurring lines, the hours past what they give, their milestones and the top-ups that have a price. Each is billed once.

| | |
| --- | --- |
| **Menu** | **Content** → **Agreements**, the **Billing** card; **Settings** → **Agreements** → **Billing** |
| **Permission** | Manage agreements with accounts; View invoices to see how the billing stands; Issue invoices to bill now, bill again, and change how or from when an agreement is billed; Manage the agreement billing settings |
| **Feature** | Agreement Billing |

<AskYourAdmin />

## Choose how agreements are collected

- **By hand**: invoices are issued, and the account pays them itself. Nothing is ever charged.
- **Automatically**: invoices are issued and charged to the account's default payment method on the day they are due.

Set what new agreements do under **Settings** → **Agreements** → **Billing**. To do otherwise for one agreement, open it, choose **Collected** on its **Billing** card, and save. Changing the settings later doesn't change agreements that are already billed. You need **Issue invoices** to change it; without it the fields are read only. A copy of an agreement starts with the settings, whatever the original does.

When you change an agreement to **By hand**, the charges that were planned are taken off, also for invoices that aren't issued yet. When you change an agreement to **Automatically**, its unpaid invoices are charged too: at once when they are due, else on their due date. That includes invoices issued while it was collected by hand. A charge you took off an invoice yourself stays off.

An invoice whose payment reminders are paused, because the customer disputes it or arranged to pay later, isn't charged, also when its charge was planned already. The same goes for every invoice of a customer whose reminders are paused. The card lists it under **Reminders paused**. Resume the reminders, and it is charged within about two hours. The wait isn't a failed charge: the customer gets no message about it, only the invoice, if they don't have it yet. A charge that was already on its way when you paused the reminders can still go through.

When an agreement gets another account, it goes to **By hand**, and the card says so. Nothing of it is charged automatically any more, neither to the new account nor to the one before. To charge the new account, someone with **Issue invoices** chooses **Automatically** again, or chooses it in the same save as the account. Open invoices of the account before stay open, are listed under **Owed by another account**, and are never charged automatically: collect them by hand.

The same settings page has the **Payment term** of these invoices, **Send invoices collected by hand** and **Credit unused days**.

## When it bills

An active agreement is billed on its own, within the hour:

- Lines billed in advance, on the first day of each month, quarter or year.
- Lines billed in arrears, on its last day.
- Hours past what the agreement gives, three days after the period ends, at its **Overage rate**. Hours logged later than that are billed with the next period, or, when the agreement ended and wasn't renewed, on a line of their own for up to 90 days.
- Milestones, on their due date.
- A top-up, when it is bought.

An agreement that starts, changes or ends inside a period is billed by the day for the lines set to be, and whole for the others.

**Billed from** is the first day billed. Leave it empty to bill a new agreement for everything, also a deposit due before it starts. When such an agreement is collected automatically, activating it with a first day before today charges the customer for the days since, so you need **Issue invoices**; without it, have it start today or ask someone who has it. The same goes for one that ended already and renews automatically, because it is renewed at once for the days since: without the permission, turn off its automatic renewal. An agreement that was active for more than a month before its billing started is billed from the day it started, not for the past. Fill it in to say otherwise; it can't change once something is billed. What was due before that day is listed on the card under **Not billed**, so you can invoice it yourself if you need to. To bill a milestone listed there after all, mark it billable.

## Extra hours without a rate

Hours past what the agreement gives, when it has no **Overage rate**, are listed on the card under **Not billed**. They still belong to the agreement, so you don't find them when you bill time on another invoice. An overage rate you enter now bills the periods that start from now on: the period that runs keeps the rate it started with, or none. Hours of earlier periods stay listed. To bill them too, open the **Lifecycle** card and, under **What you change now**, enter a **Reason** and the first day of the earliest period to bill under **In effect from**, and save. **Billed from** still limits how far back it goes. When the agreement is collected automatically, this charges the customer, so you need **Issue invoices**. You need it for every other change that bills days before today, such as a later end for an agreement that ended or a milestone that was due.

Enter **0** as the rate when extra hours are free: they are then neither billed nor listed.

Hours logged for a day before the agreement starts or after it ends aren't its own: bill them on any invoice. So are hours you log more than 90 days after an agreement ended.

## Hours for a renewal that isn't active yet

When an agreement ended and its renewal still waits, for a signature say, hours logged for the renewal's days are shown on the ended agreement's card under **Waiting for the renewal**. The renewal counts them once it is active, so you can't bill them on another invoice meanwhile. Cancel or delete the renewal to bill them yourself.

## See how the billing stands

The **Billing** card shows the next invoice, the plans, and the last invoices with whether they are paid. What a plan comes to shows only if you may see the agreement's prices. **Bill now** invoices what is due without waiting for the next hour. Pressing it twice makes no second invoice.

## Ask the AI assistant what will be billed

With AI on, give an AI profile the **Billing agent**. Ask it, for example, *what will we bill on agreements this month, and what isn't billed?* It shows each invoice to come with its total, and why something is left out: hours without a rate, days before the first day billed, a suspended agreement or a voided invoice.

Ask it to bill what is due, and it shows you the invoices first. It bills them only when you agree, and never ahead of their day.

The person chatting needs **View agreements with accounts and their hours**, **View agreement prices, costs and profitability** and **View invoices** to ask, and **Manage agreements with accounts** and **Issue invoices** to bill.

## Delete or void an invoice

- **Deleted** while it was a draft: what it asked for is billed again within the hour.
- **Voided**: it isn't billed again by itself. Under **Void invoices** on the card, choose **Bill again** to bill what it asked for, as it comes to now. When the agreement is collected automatically, it is charged too.

## No payment method to charge

When an agreement is collected automatically and its account has no default payment method, the card says **No payment method to charge**, and its invoices stay unpaid. Send the link shown there to someone who manages the account's billing; they add the payment method themselves. The message goes away once they have, and the open invoices are charged within the hour, or at once with **Bill now**.

An invoice that was paid in full and whose payment is taken back, by the bank or by you, is owed again but isn't charged automatically any more. The same goes for one that was written off and is collected again. Send the invoice or its share link so that the customer pays it, or record a payment you took another way. There is no button to charge the saved payment method again. If you revise such an invoice, or one whose scheduled charge you canceled, the revision isn't charged automatically either, and the editor doesn't let you tick **Charge the customer's saved payment method**. When only a part was paid and that part is taken back, the invoice is still charged on its due date.

## Suspend, cancel or change an agreement

- **Suspended**: nothing is billed until it resumes. An unpaid invoice for days it is suspended isn't charged automatically either. An agreement that reaches its end while it is suspended stays suspended: resume or cancel it to have its last extra hours billed.
- **Canceled**: billing stops. Hours past what it gave are still billed once the last period closes.
- **Changed**: the new terms are billed from the day they take effect. A line that is billed by the quarter instead of the month, say, starts after the last day already billed.

If days were billed that no longer run, a **draft credit note** is made for them: when you cancel or reduce the agreement, or, after a suspension, when it resumes or is canceled. Until you issue or delete it, the unpaid invoice isn't charged automatically. Open the invoice, review the credit note, choose how it is given back, and issue it. What you credited yourself on the same invoice line is taken into account. Lines that aren't billed by the day are never credited. If you delete the draft, it is made again within the hour. To credit nothing, turn **Credit unused days** off.

Hours removed after their period closed give nothing back on their own. Issue a credit note by hand on the invoice that billed them.
