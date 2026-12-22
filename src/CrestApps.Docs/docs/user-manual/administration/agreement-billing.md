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
| **Permission** | Manage agreements; View invoices to see how the billing stands; Issue invoices to bill now; Manage the agreement billing settings |
| **Feature** | Agreement Billing |

<AskYourAdmin />

## Choose how agreements are collected

- **By hand**: invoices are issued, and the account pays them itself. Nothing is ever charged.
- **Automatically**: invoices are issued and charged to the account's default payment method on the day they are due.

Set what new agreements do under **Settings** → **Agreements** → **Billing**. To do otherwise for one agreement, open it, choose **Collected** on its **Billing** card, and save. Changing the settings later doesn't change agreements that are already billed.

The same settings page has the **Payment term** of these invoices, **Send invoices collected by hand** and **Credit unused days**.

## When it bills

An active agreement is billed on its own, within the hour:

- Lines billed in advance, on the first day of each month, quarter or year.
- Lines billed in arrears, on its last day.
- Hours past what the agreement gives, three days after the period ends, at its **Overage rate**.
- Milestones, on their due date.
- A top-up, when it is bought.

An agreement that starts, changes or ends inside a period is billed by the day for the lines set to be, and whole for the others.

**Billed from** is the first day billed. Leave it empty to bill a new agreement from its start. An agreement that was active for more than a month before its billing started is billed from the day it started, not for the past. Fill it in to say otherwise; it can't change once something is billed.

## See how the billing stands

The **Billing** card shows the next invoice, the plans, and the last invoices with whether they are paid. **Bill now** invoices what is due without waiting for the next hour. Pressing it twice makes no second invoice.

## No payment method to charge

When an agreement is collected automatically and its account has no default payment method, the card says **No payment method to charge**, and its invoices stay unpaid. Send the link shown there to someone who manages the account's billing; they add the payment method themselves. The message goes away once they have, and the open invoices are charged within the hour, or at once with **Bill now**.

## Suspend, cancel or change an agreement

- **Suspended**: nothing is billed until it resumes.
- **Canceled**: billing stops. Hours past what it gave are still billed once the last period closes.
- **Changed**: the new terms are billed from the day they take effect.

If days were paid for that no longer run, a **draft credit note** is made for them. Open the invoice, review the credit note, choose how it is given back, and issue it. Lines that aren't billed by the day are never credited. To credit nothing, turn **Credit unused days** off.
