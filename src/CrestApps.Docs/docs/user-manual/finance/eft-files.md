---
sidebar_label: EFT files
title: EFT files
description: "Pay people and suppliers by EFT bank file: set up the EFT originator your bank gave you, send bank files, and record what the bank returns or refuses."
technical_manual:
  - modules/eft
---

EFT (electronic funds transfer) pays people by bank file. You make the file here, upload it on your bank's website, and the bank deposits the money in each person's account. Nothing is sent to the bank for you.

## Supported formats

**Canada (CPA 005)** is the only one so far: files in Canadian dollars, from and to accounts in Canada. No bank has accepted a file made here yet, so a test file comes first.

| | |
| --- | --- |
| **Menu** | **Banking** → **EFT originators**, **Banking** → **Disbursement batches** |
| **Permission** | Manage EFT originators; Download EFT files, which hold full account numbers; Manage disbursements |
| **Feature** | EFT Origination and Disbursements (Banking module) |

<AskYourAdmin />

## Before you start

Ask your bank to set up EFT files (it may call them **CPA 005** or **AFT** files) for the business's account. It gives you an originator ID, a data centre number and the names to use.

## Add the business's account and the originator

1. Open **Banking** → **Bank accounts** and add the business's account. Set **Country** to `CA` and **Currency** to `CAD`. For the routing number, type the transit and institution numbers with a dash between them, such as `12345-001`. After you save, check the line under it, such as "Institution 001, transit 12345".
2. Open **Banking** → **EFT originators** and choose **Add EFT originator**.
3. Give it a **Name** and choose the **Bank account**.
4. Fill in the values from your bank, exactly as it wrote them, and choose **Save**.

| Field | What it does |
| --- | --- |
| **File format** | The standard of the bank's country. It is chosen for you when only one fits the account. |
| **Send bank files with it** | On, files are made with it. One originator per bank account can be on. |
| **Originator ID** | Your business's number at the bank for these files. |
| **Data centre** | Five digits: where the bank receives the files. |
| **Short name** | Shown on the payee's bank statement. |
| **Full name** | The business's full name. |
| **Clearing user ID** | Leave it empty to send the originator ID, which most banks expect. |
| **Transaction code** | For payments that don't say what they are for, such as `450`. Pay is always sent as payroll. |
| **First file number** | If you sent files from another system before, the number after its last one. |
| **Most to send in a file** | A file over this amount is not made. |

Under **Your bank's own rules**, fill in only what your bank's file specification asks for:

| Field | What it does |
| --- | --- |
| **First line of the file** | A line before the header, which some banks use to route an upload. |
| **Number of a test file** | What the bank wants in place of the number, such as `TEST`. |
| **Most days ahead** | How far ahead the bank takes a payment. Empty for 173 days. |
| **Keep money sent and money collected in files of their own** | For a bank that doesn't take both in one file. |

## Send your bank a test file

1. In **Banking** → **EFT originators**, open the originator's menu and choose **Make a test file**. You also need the permission to download EFT files.
2. Send it to your bank the way it asks for test files. The file pays 1.00 from your account to itself, and it takes no file number. When **Number of a test file** is empty, it carries the number of your next real file.
3. Wait for the bank's answer before you pay anyone.

## Add people's accounts

Add each person's account with **Country** `CA` and **Currency** `CAD`, or let them add it under **My bank accounts**. Check it, for example against a void cheque, and set it to **Verified**. Money goes only to verified accounts.

## Send a file

1. In **Banking** → **Disbursements**, tick the pending payments, set the day the money should arrive, and choose **Batch to send by Bank file (EFT)**. Pay from a pay run is listed here too. Choose a day banks are open: holidays are not skipped for you.
2. In **Banking** → **Disbursement batches**, open the batch's menu and choose **Release**. The file is made.
3. In the same menu choose **Download the bank file**, and upload it on your bank's website. The file holds account numbers: keep it safe, and upload it only once. If someone took it already, you are asked first.
4. After you uploaded it, choose **Mark the file sent**. The batch can't be marked paid before that.
5. When the bank has paid it, choose **Mark paid** in the batch's menu.

## When something comes back

| What the bank says | What to do |
| --- | --- |
| It returned one payment, such as a closed account | In **Banking** → **Disbursements**, search for the reference the bank gives, such as `0000000012-000003`. In the payment's menu, choose **The bank returned it**, and enter the bank's code or reason. Correct the person's account and pay them again. |
| It refused the whole file | In the batch's menu, choose **The bank refused the file**. Nobody in it is paid, and each payment has to be made again. Ask the bank which number the next file must have. If it is not the next one here, open the originator's menu and choose **Set the next file number**. |

## Good to know

- E-transfers are not sent from here. Send one from your bank, and record the payment as paid outside the system.
- Money can't be collected from customers' accounts this way.
