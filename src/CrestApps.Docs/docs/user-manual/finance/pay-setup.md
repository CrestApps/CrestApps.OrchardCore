---
sidebar_label: Pay schedules and pay codes
title: Pay schedules and pay codes
description: "Set how often people are paid and when, with the overtime week and pay dates, and the pay codes hours and amounts are paid under, shared by the time clock and payroll."
technical_manual:
  - modules/payroll
---

A **pay schedule** says how often people are paid and on which day. A **pay code** names what a line of pay is for: regular hours, overtime, a bonus, a deduction. The time clock and payroll use the same schedules and codes.

| | |
| --- | --- |
| **Menu** | **Payroll** → **Management** → **Pay Schedules**, **Payroll** → **Management** → **Pay Codes** |
| **Permission** | Manage pay setup |
| **Feature** | Pay Setup (turned on with the Workforce Time Clock or Payroll) |

<AskYourAdmin />

The video shows the whole page: a pay schedule, its pay date, the pay codes and what they calculate.

<YouTube video="payroll-pay-schedules-and-pay-codes" title="Video of pay schedules and pay codes" />

## Add a pay schedule

1. Open **Payroll** → **Management** → **Pay Schedules** and choose **Add Pay Schedule**.
2. Give it a **Name** and choose its **Periods**: every week, every two weeks, every four weeks, twice a month, every month, every quarter or every year.
3. For weekly, every two weeks and every four weeks, set **A period starts on** to any day a period starts. For twice a month, set the day the **second period starts on** (the 16th unless you change it).
4. Set the day the **overtime week starts on**.
5. Under **Pay Date**, choose whether people are **Paid** a number of days after the period ends, or on fixed days of the month (monthly and twice-a-month schedules; 0 is the last day of the month). Under **On a day off**, choose what happens when that day is a weekend: pay the business day before, pay the business day after, or keep the day.
6. Set **Approve by**: how many days before the pay date a pay run must be approved.
7. Under **A year with an extra pay date**, choose whether a salary is paid as usual each time (the year then pays one pay more) or divided by that year's pay dates. Some years have 27 pay dates every two weeks, or 53 every week; hourly pay is not affected.
8. Leave **In use** checked while the schedule may be chosen.
9. Choose **Save**. Open the schedule again to see its next four periods and their pay dates.

Changing a schedule doesn't change timesheets or pay runs already made.

The two chapters below add a schedule and then set its pay date.

<YouTube video="payroll-pay-schedules-and-pay-codes" title="Video of adding a pay schedule and setting its pay date" start={82} end={184} />

## Pay codes

When the time clock or payroll is first turned on, the usual codes are added: regular, overtime, double time, paid time off, predictability pay, holiday, weekend and unpaid.

| Field | What it does |
| --- | --- |
| **Code** | Short and unique, such as REG. |
| **Name** | What the code is called in lists and on statements, such as Regular. |
| **Class** | Earning, deduction, employer contribution, imputed income (taxed, not paid), reimbursement (paid, not taxed), or memo (shown only). |
| **Pays for** | Regular hours, overtime, double time, holiday hours, weekend hours, paid time off, predictability pay, call back, a shift differential, unpaid time, salary, bonus, commission, tips, a reimbursement, a loan or advance repayment, a plan contribution, or (with the Garnishments feature on) a garnishment. |
| **Multiplier** | What the hourly rate is multiplied by, such as 1.5 for overtime. Type a dot for decimals. |
| **Premium an hour** | Paid on top of the hours, such as for a shift differential. |
| **Export code** | What an outside payroll system calls it, when that differs from the code. |
| **In use** | Clear it to stop choosing the code. |
| **Shift Differential Hours** | With the Workforce time clock on, a card with **Hours** (the window a shift differential applies in, in the worker's time; an end before the start runs past midnight) and **On** (the days it starts on). |

The chapter below shows the list of pay codes and the editor.

<YouTube video="payroll-pay-schedules-and-pay-codes" title="Video of the pay codes" start={184} end={246} />

<YouTube video="workforce-pay-codes-and-payroll-export" title="Video of a shift differential pay code" start={132} end={167} />

## How payroll calculates and taxes a code

With Payroll on, people with the **Manage payroll settings and employers** permission for every employer see four cards on each pay code: **Calculation**, **Taxes**, **Limits** and **Rules**. When Payroll is turned on it also adds salary, bonus, commission, tips, cash tips reported, a tip credit make-up, an expense reimbursement and a loan repayment, unless that code already exists. A code nobody set up follows its class: earnings are taxed, deductions are taken after taxes, reimbursements and employer contributions aren't taxed.

- **Calculated as**: hours times the rate, an amount (from a pay item or an entry), a percent of earnings (choose which under **Percent of**, or none for every earning), or a percent of disposable earnings (deductions only).
- **Taxes**: for each tax, whether the amount counts. A deduction marked **Not taxed** for income tax, such as a retirement plan, is taken before income tax and lowers the wages it is worked out on, but not the other taxes' wages.
- **Supplemental pay**, **Counts in the regular rate**, **Counts as hours worked** and **Recalculated by retro pay**: how overtime, supplemental withholding and retro pay treat the code.
- **Limits**: the most taken or paid per pay period, per calendar year and ever. Add a yearly row when the limit changes for a new year. Once a person reaches a limit, the code takes nothing more until the next period or year.
- **Priority** and **When pay is too small**: the order deductions are taken in, and whether what couldn't be taken is dropped or owed for the next pay (deductions only).
- **Part of a period**: whether a fixed amount, such as a salary, is cut by the days a person was employed in a period they were hired in, left or had a pay change in.
- **Tax form fields** (on the **Rules** card): the boxes of tax forms the code is reported in, such as box 12 of the W-2.

The two chapters below show what a code calculates and the limits it keeps.

<YouTube video="payroll-pay-schedules-and-pay-codes" title="Video of how a pay code is calculated, taxed and limited" start={246} end={355} />

## Turn off instead of delete

A schedule a time clock policy, a timesheet or a pay profile uses, or a code a time off type, a timesheet, a pay item or another code's percent uses, can't be deleted: the page says what uses it. Clear **In use** to stop choosing it.

## Moving from the time clock's pay periods

Sites that used **Workforce** → **Time Management** → **Pay Periods** and **Pay Codes** find the same records, with the same settings, under **Payroll** → **Management** after the update. Everyone who could manage time clock policies can manage them there.
