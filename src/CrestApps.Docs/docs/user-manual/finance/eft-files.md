---
sidebar_label: EFT files (Canada)
title: EFT files (Canada)
description: "Pay people and suppliers in Canada by direct deposit: set up the EFT originator your bank gave you, send bank files, and record what the bank returns or refuses."
technical_manual:
  - modules/eft
---

Canadian banks pay by EFT (electronic funds transfer). You make a bank file here, upload it on your bank's website, and the bank deposits the money in each person's account.

| | |
| --- | --- |
| **Menu** | **Banking** → **EFT originators**, **Banking** → **Disbursement batches** |
| **Permission** | Manage EFT originators; Download EFT files, which hold full account numbers; Manage disbursements |
| **Feature** | Direct Deposit (EFT, Canada) (Banking module) |

<AskYourAdmin />

## Before you start

Ask your bank to set up EFT files (it may call them **CPA 005** or **AFT** files) for the business's account. It gives you an originator ID, a data centre number and the names to use.

## Add the business's account and the originator

1. Open **Banking** → **Bank accounts** and add the business's account. Set **Country** to `CA` and **Currency** to `CAD`. For the routing number, type the transit and institution numbers as a cheque shows them, such as `12345-001`.
2. Open **Banking** → **EFT originators** and choose **Add EFT originator**.
3. Give it a **Name** and choose the **Bank account**.
4. Fill in the values from your bank, exactly as it wrote them, and choose **Save**.

| Field | What it does |
| --- | --- |
| **Send bank files with it** | On, files are made with it. One originator per bank account can be on. |
| **Originator ID** | Your business's number at the bank for these files. |
| **Data centre** | Five digits: where the bank receives the files. |
| **Short name** | Shown on the payee's bank statement. |
| **Full name** | The business's full name. |
| **Clearing user ID** | Leave it empty unless the bank gave you one. |
| **Transaction code** | What payments other than pay are, such as `450`. Pay is always sent as payroll. |
| **First file number** | If you sent files from another system before, the number after its last one. |
| **Most to send in a file** | A file over this amount is not made. |

:::warning
Make a small file first and ask your bank to check it. Wait for its answer before you pay anyone with it.
:::

## Add people's accounts

Add each person's account with **Country** `CA` and **Currency** `CAD`, or let them add it under **My bank accounts**. Check it, for example against a void cheque, and set it to **Verified**. Money goes only to verified accounts.

## Send a file

1. In **Banking** → **Disbursements**, tick the pending payments, set the day the money should arrive, and choose **Batch to send by Bank file (EFT, Canada)**. Pay from a pay run is listed here too. Choose a day banks are open: holidays are not skipped for you.
2. In **Banking** → **Disbursement batches**, open the batch's menu and choose **Release**. The file is made.
3. In the same menu choose **Download the bank file**, and upload it on your bank's website. The file holds account numbers: keep it safe, and upload it only once.
4. When the bank has paid it, choose **Mark paid** in the batch's menu.

## When something comes back

| What the bank says | What to do |
| --- | --- |
| It returned one payment, such as a closed account | In **Banking** → **Disbursements**, search for the reference the bank gives, such as `0012-000003`. In the payment's menu, choose **The bank returned it**. Correct the person's account and pay them again. |
| It refused the whole file | In the batch's menu, choose **The bank refused the file**. Nobody in it is paid, and each payment has to be made again. |

## Good to know

- E-transfers are not sent from here. Send one from your bank, and record the payment as paid outside the system.
- Money can't be collected from customers' accounts this way.
