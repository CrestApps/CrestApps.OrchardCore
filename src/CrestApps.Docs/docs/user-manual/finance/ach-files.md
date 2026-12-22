---
sidebar_label: ACH files and returns
title: ACH files and returns
description: "Set up the ACH originator your bank gave you, send bank files once, import the bank's returns and corrections, and watch the return rates."
technical_manual:
  - modules/ach-origination
---

When the business pays by direct deposit, the payments travel to your bank in an ACH file. These screens hold what your bank gave you to send such files, every file you made and what the bank sent back about it.

| | |
| --- | --- |
| **Menu** | **Banking** → **ACH files**, **Banking** → **ACH returns**, **Banking** → **ACH originators** |
| **Permission** | View ACH files and returns; Send ACH files and record what the bank did with them; Download ACH files, which hold full account numbers; Import and settle ACH returns; Manage ACH originators and settings |
| **Feature** | ACH Origination (Banking module) |

<AskYourAdmin />

## Add an ACH originator

An originator is what your bank gave the business to send files from one of its accounts. Have the bank's letter or e-mail at hand and type the values exactly as it wrote them.

1. Open **Banking** → **ACH originators** and choose **Add ACH originator**. You can also open the business's bank account and choose **Add ACH originator** there.
2. Give it a **Name** and choose the **Bank account** the files are sent from.
3. Fill in the values from your bank, and choose **Save**.

| Field | What it does |
| --- | --- |
| **Send bank files with it** | On, files are made with it. One originator per bank account can be on. |
| **Company name** | Shown on the payee's bank statement. |
| **Company identification** | Often the business's tax id with a 1 before it. |
| **Immediate origin**, **Immediate origin name** | Who sends the file, as the bank knows you. |
| **Immediate destination**, **Immediate destination name** | The bank that receives the file. Leave the number empty for the account's own bank. |
| **Originating bank (ODFI)** | The bank that sends the payments. Leave it empty for the account's own bank. |
| **Entry description** | What the payment is, such as PAYROLL, when a batch doesn't say. |
| **Discretionary data** | Leave it empty unless your bank asks for it. |
| **Files are sent** | How the files reach the bank. By hand, you download each file and upload it on the bank's site. |
| **Allow same-day entries** | Lets payments arrive the day the file is sent. Off unless your bank agreed to it. |
| **Add an offset entry** | Ends each batch with an entry on the business's own account. Only when your bank asks for it. |
| **Most to send in a file**, **Most to send in a day**, **Most to collect in a file**, **Most to collect in a day** | A file over a limit is not made. Leave a limit empty for none. |
| **Unauthorized returns**, **Administrative returns**, **All returns** | The share of returned debits, in percent, above which the report shows an alert. |

## Send a file to the bank

A file is made when a [batch of disbursements](./disbursements.md#send-a-batch) is released.

1. Open **Banking** → **ACH files** and choose **Open** on the file.
2. Choose **Download**, and upload the file on your bank's site. It holds full account numbers: delete it from your computer afterwards.
3. Once the bank has it, choose **Mark sent**. If you did not upload it, choose **Not uploaded, let it be sent**: until you choose one of them, the site does not send the file.
4. When the bank says it took the file, choose **Mark accepted**.

If **Download** asks whether you are sure, the bank may have the file already: someone downloaded it before, or the bank sent something back that can be about one of its payments. Ask your bank first. Uploading a file twice pays or collects everything twice. While such an answer waits, the site does not send the file either: mark the file sent if the bank has it, or settle the line under **Banking** → **ACH returns**.

If the bank refuses the file, or you decide not to send it, choose **Mark rejected or not sent** and say why. For a file that was downloaded or sent, or may have been, ask your bank first and tick that it did not process it. The payments are closed as failed, and this can't be undone. A file the bank sent returns for was processed, so it can't be marked rejected.

| Status | Means |
| --- | --- |
| **Not sent** | The file is made and waits for you. |
| **Downloaded, not marked sent** | Someone downloaded the file, so the bank may have it. The page shows who and when. Choose **Mark sent**, or **Not uploaded, let it be sent**. |
| **Being sent** | The site is sending the file. Wait until the time shown before you do anything. |
| **Being sent: check with the bank** | The site started to send it and did not hear back. Ask the bank whether it has the file. If it does, choose **Mark sent**. If it does not, choose **Let it be sent again**, or **Mark rejected or not sent** when you don't want to send it. |
| **Sent** | The bank has the file. The site also records this by itself when you import a return or a correction that fits one of its payments and someone downloaded or sent the file. |
| **Accepted by the bank** | The bank said it took the file. |
| **Rejected or not sent** | No money moved for it. It can't be downloaded any more. |

## Import what the bank sends back

Your bank sends a file when payments come back, or when an account's details must be corrected.

1. Open **Banking** → **ACH returns** and choose **Import the bank's file**.
2. Choose the **File**, or paste its text, and choose **Import**.

The page says how many payments were marked returned, how many corrections wait, and what a person must look at. Importing the same file again changes nothing.

A line must fit its payment: the trace number, the bank, the amount, and the account number when the bank gives it. The site never decides about a line that doesn't fit. A payment a return names is not marked paid until someone says whether it came back. A return that came before the payment was made is about something else, and holds nothing.

| Status | Means | What to do |
| --- | --- | --- |
| **Applied** | The payment was marked returned, or the bank account was corrected. | For a return, ask the payee for another account. For a correction, look at the account. If it is **Unverified**, verify it again. If it shows **Check before paying**, see [Check a corrected account](bank-accounts.md#check-a-corrected-account). |
| **Waiting to be applied** | A notice of change: the payment went through, but the account's details must change before the next one. | Choose **Apply the change** by the day shown. |
| **Needs a person** | The site changed nothing. The reason is shown with it. | When the menu shows **Try again**, do what the reason says first: turn the payment's feature on, or mark its file sent if the bank has it. For a return that doesn't fit its payment, ask your bank. If the payment did come back, choose **Apply to this payment**, pick the payment if there are several, and confirm. If it did not, choose **Settle the return**, tick the payment, write what the bank said, and choose **Record as not returned**: the payment is then marked paid with its batch. |
| **No payment found** | No payment has this trace number, or the one that has it goes the other way: the bank sent back a debit and the payment is a deposit, or the reverse. | Check that the file is for this business. If you may not see every payment, ask someone who may to settle the return or to import the file too. Until then, a file with a payment that has the trace number is not sent. |
| **Reviewed** | A person looked at it. | Nothing, unless the menu still shows **Settle the return**. Someone who may see the payment then says there whether it came back. |

Applying a change also needs the **Manage bank accounts** permission.

## Watch the return rates

Banks follow how many of a business's debits come back, and can stop a business whose rate is too high. Open **Reports** and choose **ACH return rates**. For each originator you see what was sent and returned in the period, and an **Alert** when its debits pass one of its limits.

## Change the rules

**Settings** → **Banking** holds two values that follow the ACH rules. Confirm both with your bank.

| Field | What it does |
| --- | --- |
| **Largest same-day entry** | A file with a larger payment that should arrive the same day is not made. |
| **Banking days to apply a notice of change** | Sets the day shown on each notice of change. |

## If something is refused

| Message | What to do |
| --- | --- |
| The day is not a banking day | Banks don't move money on weekends and bank holidays. Choose the day the message names. |
| The payment would arrive today | Choose the next banking day, or ask your bank about same-day entries. |
| The file is over a limit | Send fewer payments in the batch, or change the originator's limit. |
| The day the money of the file arrives has passed | Choose **Mark rejected or not sent**, then make the payments again with a later day. |
| The file is being sent now | Wait until the time shown. If it is still not marked sent then, ask your bank. |
| The bank sent back returns or notices of change for this file | The bank processed the file, so it can't be sent again or rejected. |
| The bank sent back a line for a payment of this file | The site does not send a file the bank may have. If the bank has it, choose **Mark sent**. If not, settle the line under **ACH returns** first. |
| No ACH originator sends files from the account | Add an originator for the bank account, or turn its originator on. |
