---
sidebar_label: Time Approval
title: Time Approval
description: "Submit your week of time for approval, approve the time of the people you manage, recall a period, correct approved time, and see what approved time bills."
technical_manual:
  - modules/time-approval
---

Time Approval lets people submit their time for a period, such as a week, and their manager approve it before it is billed to customers or paid. Approved time that a customer's agreement doesn't cover becomes a charge on the customer's next invoice.

| | |
| --- | --- |
| **Menu** | **Time tracker** → **My week**, **Time approvals**; **Approvals** to decide; **Settings** → **Time approval** with Payroll |
| **Permission** | Submit one's own time for approval; Approve the time of the people one manages |
| **Feature** | Time Approval; Invoicing Billing for the charges; Workforce Time Clock to approve through timesheets |

<AskYourAdmin />

## Submit your week

1. Go to **Time tracker** → **My week**, or select **Review and submit my week** on **My time**.
2. Check each day's time. Use the arrows to see the period before or after.
3. Select **Submit**. Your time for the period is locked until it is approved, sent back or recalled.

You can't submit while time is still running: clock out first. A day with more than 24 hours of time can't be submitted either; correct it first. Your period is your pay period when you have a pay schedule, otherwise the week from Monday to Sunday in your time zone (or the period chosen under **Settings** → **Professional services**).

## Approve time

Your manager, and people with **Approve the time of the people one manages** for the people they manage, are asked to decide. Open the request from **Approvals**, or from **Time tracker** → **Time approvals** → **View** → **Open request**, then select **Approve** or **Reject**. A rejected period goes back to its person with your note, and can be corrected and submitted again.

When a timesheet of the Workforce time clock is approved, the same period of the worker's time is approved too. If the worker already submitted that time, also as part of a longer or shorter period, its request stays with its approvers: they decide it in **Approvals**, and you see a warning that the timesheet didn't approve it. Time that is approved already stays as it is.

## Recall a period

Open the period from **Time approvals** and select **Recall**, with a reason. A submitted period goes back to open and its request is withdrawn. If someone approves it before you recall it, nothing changes and you are asked to reload the page. An approved period goes back to open too, and its charges are withdrawn, unless one of them is already on an invoice: correct it instead.

When another period that was submitted later also covers this time, such as two weeks submitted after the first week was approved, recall that one first. Until then, correct approved time by a reversal.

## Correct approved time

On **Time tracker** → **Time entries**, open the entry and change it, with a reason. Approved time is changed by a reversal: the change is kept with the entry and in the period's history, and its charge follows. A charge already on an invoice stays; more minutes become a new charge, and fewer minutes are noted for a credit on that invoice.

## What approved time bills

When a period is approved, each entry of a billable stage is priced at its rate on that day, and the price is kept. Time the entry's agreement covers isn't billed here; hours past what the agreement includes are billed by [Agreement Billing](../administration/agreement-billing.md) once their period closes. Other billable time becomes charges under **Commerce** → **Unbilled charges**, one per entry, ready for the customer's next draft invoice. Work order time is billed by the work order. **Time approvals** shows **Posted** once the charges are made.

| Field on Time Approvals | What it shows |
| --- | --- |
| **Person and period** | Whose time and which days |
| **Status** | Open, Submitted, Approved, Posted or Sent back |
| **Hours** | The hours submitted, and how many are billable |

## Pay approved time

With Payroll on, an administrator can choose a **Pay code** under **Settings** → **Time approval**. Approved Payable hours of people with a pay profile are then handed to payroll under that code. People who clock in with the time clock are paid from their timesheets instead.
