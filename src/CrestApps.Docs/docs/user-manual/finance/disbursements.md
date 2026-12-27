---
sidebar_label: Disbursements
title: Disbursements
description: "Send the business's payments in batches: as a bank file (ACH), by printed check, or recorded when paid another way, and follow each one until the bank pays it."
technical_manual:
  - modules/banking
---

Disbursements are the payments the business sends out: pay deposits, vendor payments, refunds. Each one is sent in a batch, as a bank file your bank processes, as printed checks, or recorded when you paid it another way, and you follow it until the bank pays it.

| | |
| --- | --- |
| **Menu** | **Banking** → **Disbursements**, **Banking** → **Disbursement batches** |
| **Permission** | View disbursements; Manage disbursements |
| **Feature** | Disbursements (Banking module); Direct Deposit for ACH bank files to US dollar accounts; Direct Deposit (EFT, Canada) for bank files to Canadian dollar accounts |

<AskYourAdmin />

<YouTube video="banking-disbursements" title="Video overview of disbursements: recording a payment, the list, batching, releasing a batch and who sees which payments" />

## Set up bank files

Add an ACH originator for the business's account payments leave from, with what your bank gave you: see [ACH files and returns](./ach-files.md#add-an-ach-originator). In Canada, add an EFT originator: see [EFT files (Canada)](./eft-files.md), which also says how to send the file and what to do when the bank returns a payment.

## Record a payment

<YouTube video="banking-disbursements" title="Video of recording a disbursement" start={96} end={146} />

Payments from features such as Payroll appear on their own. To record one by hand:

1. Open **Banking** → **Disbursements** and choose **Record a disbursement**.
2. Choose how it is sent, the account it leaves from, the amount and, for a bank file, the payee's verified bank account.
3. Choose **Record**.

Recording the same payment twice gives the same disbursement, so a feature that retries never pays twice.

## Send a batch

<YouTube video="banking-disbursements" title="Video of batching payments" start={173} end={212} />

1. In **Banking** → **Disbursements**, tick the pending payments. Leave **Arrives** empty to keep their own date, such as a pay run's pay date (payments without one arrive tomorrow, or on the next banking day when they are sent by ACH), or set the date the money should reach the payees. A batch arrives on one day: payments due on different days arrive on the last of them, so batch them apart to keep each day.
2. Choose **Batch to send by** and how they are sent. Payments sent another way, or from another account, stay pending.
3. Open **Banking** → **Disbursement batches**, and in the batch's menu choose **Release**.

For a bank file, choose **Show its ACH file** in the batch's menu, then **Download** it, send it to your bank and choose **Mark sent**, or let your administrator set up a data pipeline that uploads it to the bank's server. A pipeline that e-mails or saves the file leaves it for you to mark sent. A pipeline that uploads the file anywhere else than to the bank marks it sent all the same, so its address must be the bank's own. The file holds account numbers: keep it safe. A batch paid by bank file must arrive on a banking day, and today only when your bank agreed to same-day payments. For checks, print them from **Banking** → **Checks**.

## When the bank pays or returns a payment

<YouTube video="banking-direct-deposit" title="Video of importing the bank return file" start={306} end={357} />

- After the bank's return window, choose **Mark paid** in the batch's menu (a batch paid by bank file must be marked sent first, and the daily task counts its days from the latest of the arrival day, the release and the day it was sent; a payment that a return names stays unpaid until someone says whether it came back: [settle the return](./ach-files.md#import-what-the-bank-sends-back)), or have your administrator run the **Settle Disbursement Batches** workflow task every day. Workflows can also start when a batch is made, released, reopened, cancelled or settled, and when a returns file is applied.
- When the bank sends a return file, choose **Import a return file** in **Disbursement batches**. You need the **Import and settle ACH returns** permission. Returned payments are marked **Returned** with the bank's reason. A notice of change corrects the payee's bank account, which must then be verified again before money goes to it. Read the messages the page shows: a **dishonored** or **contested** return changes nothing here, so ask your bank where that payment stands, and a file whose controls are missing or don't match may be cut, so ask the bank to send it again. [ACH files and returns](./ach-files.md#import-what-the-bank-sends-back) shows each line the bank sent and what became of it.

## Check a payee's bank account with a test entry

<YouTube video="banking-direct-deposit" title="Video of checking an account with a test entry" start={143} end={170} />

On a payee's bank account, choose **Check With Test entry (prenote)**. A zero-amount entry goes in the next bank file. If the bank doesn't return it, the account becomes **Verified** when its batch is marked paid; if the bank returns it, the account is **Failed**.

## What happens to a payment

| Status | Means |
| --- | --- |
| **Pending** | Recorded, not sent yet. |
| **Batched** | In a batch that isn't released. |
| **Submitted** | In a released bank file, or paid by an issued check. |
| **Settled** | Paid. |
| **Returned** | The bank sent it back. |
| **Failed** | It couldn't be sent, or its check was voided. |
| **Cancelled** | Cancelled before it was sent. |
| **Reversed** | A settled payment that was taken back. |

## Who sees which payments

Payments a feature records can be limited to the people who look after them: pay deposits, for example, are seen only by people who run that payroll. Payments you record by hand are seen by everyone who may view disbursements.
