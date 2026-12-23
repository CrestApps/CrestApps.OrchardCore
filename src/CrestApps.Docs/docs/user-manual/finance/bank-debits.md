---
sidebar_label: Bank debits
title: Bank debits
description: "Collect what customers owe from their bank accounts, send the debits to your bank, and deal with returned ones. For payers: add, verify and use a bank account."
technical_manual:
  - modules/bank-debits
---

A bank debit takes what a customer owes from their bank account, after they signed that you may. You send the debits to your own bank in a file.

| | |
| --- | --- |
| **Menu** | **Banking** → **Bank debits**, **Settings** → **Bank debits** |
| **Permission** | View bank debits; Manage bank debits and their settings |
| **Feature** | Bank Debits (Banking module); Pay by Bank Account, so customers can pay invoices with it |

<AskYourAdmin />

## Before the first debit

1. Ask your bank whether you may collect money by ACH debit, and with which limits.
2. Set up an [ACH originator](ach-files.md#add-an-ach-originator) with its limits for collecting.
3. Have your attorney review the texts under **Settings** → **Payment authorizations**.
4. Open **Settings** → **Bank debits** and confirm the values with your bank.

| Setting | What it does |
| --- | --- |
| **Clearing time in banking days** | How long after the money moved a debit counts as paid. |
| **Times to present a debit again** | Only for missing funds. At most two. |
| **Banking days before it is presented again** | Counted from the day the return was imported. |
| **Largest debit** | Leave it empty for no limit besides those of the originator. |
| **Description on the bank statement** | What payers read beside your company name. |
| **Keep authorizations after the bank corrects an account** | Off, a customer signs again when their bank corrected the account's number. They always sign again when someone imported the correction by hand. Ask your bank before you turn it on. |
| **Tries to enter the amounts**, **Days to enter the amounts**, **Checks of one account in 30 days** | How strict the check with two small deposits is. |

## Send debits to your bank

1. Open **Banking** → **Bank debits** and choose **Make a bank file**.
2. Choose the originator and the day, then **Make the file**. Each account and authorization is checked again. The page says what was left out and why. A payment that was settled another way meanwhile, such as by check, is left out for good. A payment that only waits shows the last reason on its page and in the list.
3. [Send the file](ach-files.md#send-a-file-to-the-bank) like any other ACH file, and choose **Mark sent** once the bank has it.
4. Import the bank's returns under **Banking** → **ACH returns** every banking day.

The small deposits that verify customers' accounts leave in a file of their own:

1. Open **Banking** → **Disbursements**, tick the pending deposits and choose **Batch to send by Bank file (ACH)**.
2. Open **Banking** → **Disbursement batches**, and in the batch's menu choose **Release**.
3. Choose **Show its ACH file** in the same menu, download it, send it to your bank and choose **Mark sent**.

Until all three are done, no customer gets the deposits. For the first two steps you need the **Manage disbursements** permission. For the third you need **Download ACH files, which hold full account numbers** and **Send ACH files and record what the bank did with them**. Each of these two also lets you see the files, as **View ACH files and returns** does.

Your bank must accept both kinds of deposit: **PPD** for people's accounts and **CCD** for business accounts. Until a customer signs an authorization for the bank account, the site can't know whose it is. The deposits then go out as **CCD** when the customer is an [account](../accounts.md), also when that account is a household, and as **PPD** for any other customer. After that they follow what the customer chose as they signed.

## When a person is needed

Select **Needs a person** in the filter to see debits someone must look at. Open one to read why.

- **The customer did not allow it.** The authorization is revoked already. Talk to the customer, and keep the authorization: the bank may ask for it.
- **It was returned after it counted as paid.** The invoice is owed again.
- **The balance was settled another way**, or less is owed than the debit takes. Nothing was collected. If the invoice is collected automatically and something is still owed, the site asks for a new debit of the rest, when the customer's authorization covers it. Otherwise ask the customer to pay the rest.
- **The bank may have the debit already.** Ask your bank to stop it, or give the money back once it arrived.
- **The authorization names another bank account.** The last digits the customer signed for are not those of the account it is linked to. Revoke the authorization and request a new one for the right account.

When a debit waits a week because its bank account is still being checked, it is listed under **Commerce** → **Payment issues**, once. Finish the check, or cancel the debit.

A debit that waits, also one that waits to be presented again, can be canceled: open it and choose **Cancel the debit**. To cancel one in a file the bank doesn't have, mark the file not sent first.

When it is dealt with, choose **Record as reviewed**. This changes no payment.

## Refunds

Refund the payment as you refund any other. The money goes to the same bank account in your next disbursement file. You can refund only a debit that cleared. If the account's numbers were changed since, send the money back another way.

:::caution
A person's bank can take back an unauthorized debit about 60 days later. A refund you already sent is not returned with it.
:::

## For payers: pay from a bank account

1. Open **Bank accounts** in your account and choose **Add a bank account**. Enter the routing and account number.
2. Wait for two deposits of less than one dollar, usually one to three banking days. Enter both amounts in cents and choose **Verify**. You have only a few tries.
3. Choose **Allow payments**. Say which payments you allow and who owns the account, and enter your full name if the page asks for it. Then read the authorization and sign it.
4. Open the invoice, choose **Bank account** and pay.

The payment shows as processing for about a week or longer, while your bank can still return it. If it is returned, the amount is owed again. If your account is checked again later, the payments you allowed wait and go on once it is verified. To stop payments, revoke the authorization or choose **Remove** beside the account. A payment that was already sent may still complete.
