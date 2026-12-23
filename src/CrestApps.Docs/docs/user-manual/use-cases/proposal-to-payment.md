---
sidebar_label: Proposal to Payment
title: Win a Client and Get Paid Every Month
description: "Send a proposal, have it signed online, bill the agreement every month, collect the money from a bank account or card, and renew it."
technical_manual:
  - contract-to-cash
---

## Who it's for and what you get

For **owners** and **office managers** of a services business that sells monthly plans: managed IT, bookkeeping, marketing or maintenance.

When it is done:

- a client reads your proposal and signs it on their phone, without an account;
- the signature makes the agreement and the first invoice, so nobody types them again;
- each month's invoice goes out by itself, with hours past the plan on it, and is charged to the client's bank account or card;
- clients who don't sign, don't pay or don't set up how they pay are reminded, and you see what needs a person;
- the agreement renews at the price you set, or by a new proposal.

## Before you start

| You need | Who sets it up |
| --- | --- |
| The features **Proposals**, **Follow-ups**, **Transaction Reminders** and **Send Payment Receipts**, and **Checkout** with a payment provider for cards. For bank accounts also **Pay by Bank Account** | Your administrator, in **Tools** → **Features** |
| **Accounts** with **Account Members**, so a client's people can sign in and pay | Your administrator |
| The e-mail settings of the site, so clients get proposals, invoices and receipts | Your administrator |
| **Manage estimates**, **Manage agreements with accounts** and **Issue invoices** for the person who sends proposals | Your administrator; see [Roles and permissions](../getting-started/roles-and-permissions.md) |
| An agreement with your bank to collect by ACH, if you want to debit bank accounts | You, with your bank |
| Your master agreement, your payment authorization texts and your renewal terms, reviewed | Your attorney |

<AskYourAdmin />

:::warning[The built-in texts are drafts]
Nothing here is legal advice. Have an attorney review what your clients sign and agree to: your master agreement, the consent to sign electronically, the authorizations to charge a bank account or card, and what you say about automatic renewal. Ask your bank which debits you may make and how many days it takes until one counts as paid.
:::

## Steps

### Once, before the first client

1. **Add a type for each plan.** Under **Content** → **Agreements** → **Types**, enter the monthly line, the included hours, the price of an hour past them, the term, and how it renews: by itself, with a raise in percent, or by a proposal the client signs. See [Agreements](../administration/agreements.md).
2. **Write your master agreement.** Add it under **Content** → **Waivers** and allow signing for someone else, then choose it under **Settings** → **Proposals**. A client signs it once, with their first proposal. See [Waivers](../administration/waivers.md) and [Proposals](../commerce/proposals.md#settings).
3. **Choose how you collect.** Under **Settings** → **Agreements** → **Billing**, choose **Automatically** or **By hand**, and the payment term. See [Agreement Billing](../administration/agreement-billing.md).
4. **Set the reminders.** Choose the days clients are reminded of an open invoice. See [Transactions](../commerce/transactions.md). The days for unsigned proposals are under **Settings** → **Follow-ups**. See [Follow-ups](../administration/follow-ups.md).
5. **Set up bank debits**, if you use them. Add your bank account and an ACH originator with what your bank gave you, and send the bank a test file. See [Bank accounts](../finance/bank-accounts.md), [ACH files](../finance/ach-files.md) and [Bank debits](../finance/bank-debits.md).
6. **Turn on the workflows you want**, such as an onboarding task when a client signs. See [Automate agreements and payments](../commerce/automate-agreements-and-payments.md).

### For each client

1. **Add the company** as an account with its contact, and record the deal. See [Turn leads into deals](leads-to-deals.md).
2. **Bill work you sell first**, such as an audit. Issue an invoice for it and let the client pay. The proposal can take it off the first invoice. See [Invoicing](../commerce/invoicing.md).
3. **Send the proposal.** Put the monthly plan in one section and one-time work, such as the launch, in another. Tick **Send as a proposal to sign online** and **Deduct what the client prepaid**. See [Write a proposal](../commerce/proposals.md#write-a-proposal).
4. **Wait for the signature.** Clients who haven't signed are reminded. When the client signs, the **Proposal** card of the estimate links to the agreement and the first invoice. Check that invoice and issue it.
5. **Check what the agreement covers.** Open the agreement and look at its **Coverage** card. It needs a rule for the work that uses the hours, or tickets don't count. See [What an agreement covers](../administration/agreements.md#what-an-agreement-covers).
6. **Say who looks after the client.** Edit the account and choose the **Owner** under **Account team**. That person is told when the hours run low and when the agreement is about to end.
7. **Let the client choose how to pay.** Someone who manages the account's billing signs in and adds a card, or adds a bank account, verifies it with two small deposits and signs the authorization. See [Pay from a bank account](../finance/bank-debits.md#for-payers-pay-from-a-bank-account).

### Every month

1. **Look at the invoices.** They are issued and charged by themselves. The agreement's **Billing** card shows the next one and what is missing. See [Agreement Billing](../administration/agreement-billing.md).
2. **Send the bank file** when clients pay from a bank account: make it under **Banking** → **Bank debits**, send it to your bank and mark it as sent. See [Send debits to your bank](../finance/bank-debits.md#send-debits-to-your-bank).
3. **Import the bank's returns every banking day**, under **Banking** → **ACH returns**. A returned payment opens the invoice again. See [Import what the bank sends back](../finance/ach-files.md#import-what-the-bank-sends-back).
4. **Look at what needs a person**: **Needs a person** under **Banking** → **Bank debits**, and the open tickets of your team.
5. **Watch the hours.** The agreement shows what is used and left. The owner on the account's team is told at 80 and at 100 percent.

### When the term ends

1. **It renews by itself**: a new version of the agreement starts with the raise you set.
2. **Or by a proposal**: a draft for the next term is waiting before the end. Check it and send it. See [Renew by a proposal](../commerce/proposals.md#renew-by-a-proposal).

## Check that it works

1. Send yourself a proposal for a test account, and open its link on your phone.
2. Sign it. Within a few minutes the estimate's **Proposal** card links to an active agreement and a first invoice.
3. Open the agreement. Its **Billing** card shows the next invoice.
4. Cancel the test agreement and void its invoices when you are done.

## Tips

- An invoice paid from a bank account shows as processing for about a week. No reminder or late fee goes out while it does. An invoice that was overdue already stays overdue until the money is there.
- A payment from a bank account waits until you put it in a bank file and send it. Until then it shows as on its way, however long that takes.
- When a bank returns a debit because the customer didn't allow it, don't try again. Talk to the customer first.
- Give the people who send bank files and the people who import returns their own permissions. For two pairs of eyes, let one person make the file and another one send it.
- When the bank corrects a client's account number, the client signs the authorization again.
- A signed proposal can't be changed or withdrawn. To change the plan later, change the agreement, and its next invoice bills the difference by the day.
