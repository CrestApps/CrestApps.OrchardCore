---
sidebar_label: Pay runs
title: Pay runs
description: "Add a pay run, enter hours or bonuses, calculate, approve, pay by deposit or check, and void or reissue statements."
technical_manual:
  - modules/payroll
---

A **pay run** pays your staff for one period: everyone on one pay schedule, or the people you choose. Payroll works out each person's statement from the hours the time clock locked, their salary and pay items, and the hours and amounts entered for the run; someone other than the person who prepared it approves it.

| | |
| --- | --- |
| **Menu** | **Payroll** → **Pay runs** |
| **Permission** | Prepare pay runs, Approve pay runs, Process pay runs, Void pay statements, See pay runs (all employers, or one) |
| **Feature** | Payroll; Banking's Direct Deposit to pay to bank accounts, and its Checks to pay by check |

<AskYourAdmin />

The videos go through the sample, adding a run, entering hours and amounts, calculating and reviewing, approving, processing and paying, voiding or reissuing a statement, and the special amounts.

<YouTube video="payroll-pay-runs" title="Video overview of pay runs" />

## Try it with the sample

To try a pay run without setting everything up, run the **Payroll sample** recipe under **Configuration** → **Recipes**. It turns on Payroll and Banking, adds the 2026 federal income tax rules and Texas unemployment, and sets up the employer Contoso (with its bank account, a check layout and a pay schedule every two weeks) and four staff members with pay profiles: two on a salary paid by deposit, one paid by the hour, and one paid by check. One of them saves in a 401(k) and has a child support order. Every tax id and account number in it is made up.

Then add a pay run and leave the period empty to take the current one. Jordan Smith is paid by the hour, so enter Jordan's hours as inputs of the run, such as 80 hours of **REG** and 4 of **OT**, and choose **Calculate**.

<YouTube video="payroll-pay-runs" title="Video of trying a pay run with the sample" start={101} end={129} />

## Add a pay run

1. Open **Payroll** → **Pay runs** and choose **Add pay run**.
2. Leave the **Name** empty for a name made from the dates, the schedule and who is paid, such as **Pay for Nov 16 – Nov 29, 2026 (Weekly)** or **Final pay for Jane Doe, paid Dec 5, 2026**, or type your own. The run's number is shown next to its name, such as **#700**.
3. Choose the **Pay schedule**. People are paid on the schedule of their pay profile, so a company that pays some people weekly and others monthly adds a weekly run for the weekly people and a monthly run for the monthly ones. The schedule also gives the period and the pay date.
4. Under **Who is paid**, keep **All staff on the pay schedule**, or choose **Only the staff members I choose** and pick them, such as for a bonus for a few people or the final pay of someone who left. People you choose are paid whatever their schedule, and each needs a pay profile. Finding someone who left takes the **View staff** permission.
5. With Multiple Employers on, choose the **Employer** (see [Your company and payroll access](./payroll-employers.md)).
6. Choose the **Type**: a regular run pays salaries, hours, pay items and inputs; a supplemental or off-cycle run pays only the inputs you enter, such as bonuses, so only the people with inputs get a statement. Choose how bonuses are withheld.
7. Leave the period and pay date empty to take the schedule's current period, or enter them, and choose **Add**.

<YouTube video="payroll-pay-runs" title="Video of adding a pay run" start={129} end={198} />

<YouTube video="payroll-pay-runs" title="Video of a bonus run" start={294} end={333} />

## Enter hours and amounts

Under **Inputs of this run**, choose the person and the pay code and enter hours or an amount, such as a bonus. Hours locked in the time clock are read when the run is calculated, so they need no input. You can't enter your own pay.

Some state taxes and wage files go by the hour, such as Oregon's Workers' Benefit Fund and Washington's workers' compensation and Paid Leave. For someone paid a salary, Payroll counts the hours of their contract (**Contracted hours a week** on the staff member, or 40 a week when it is empty), for the days they were employed. Enter leave with its pay code so it isn't counted as worked. For someone who worked more than their contract, enter only the extra hours with the overtime code, or all the hours of the period with the regular code: regular hours count as part of the contract. A salary amount entered on a supplemental or off-cycle run adds no hours, so when a tax goes by them, enter its hours with the amount, or as an input of regular hours: 0 when there are none. These inputs don't change the salary unless the person also has a pay rate: the statement lists leave and regular hours the salary pays as a **Memo** line, with an amount of 0. Overtime, holiday and weekend hours and other premiums aren't part of a salary, so their hours need a pay rate or an amount, and the run warns when they have neither. Enter a rate on the staff member's **Pay** card, or an input with the amount, and calculate the run again before you process it. After that, pay those hours on an off-cycle run, as an input with the hours and an amount: an off-cycle run doesn't read timesheets, and a second regular run for the same period would pay the salary again (it warns when it does). The timesheet isn't marked as paid when the run paid none of its hours beyond the salary; when it paid some of them, the whole timesheet is marked, so they aren't paid twice.

<YouTube video="payroll-pay-runs" title="Video of entering hours and amounts" start={225} end={294} />

To enter many at once, such as a file of bonuses, use a data pipeline: read the file with **Read a media file**, rename its columns to EmployeeNumber, PayCode and Amount (or Hours) with **Select fields** if needed, add a PayRun column with the run's number (the **#** number shown next to its name), and connect **Save pay inputs**. Rows that can't be saved, such as an unknown employee number or a row of your own pay, go to its **Rejected** output with the reason: write them to a file to fix them. Running the pipeline again doesn't add a row twice: a row with the same values, or with the same value in a **Key** column, updates the input it made.

## Calculate and review

<YouTube video="payroll-calculate-review-and-approve" title="Video overview of calculating, reviewing and approving a pay run" />

Choose **Calculate**. The page shows the totals (**Statements**, **Gross**, **Employees' taxes**, **Deductions**, **Net pay**, **Employer's taxes**, **Employer contributions** and **Cash needed**), anything that blocks the run (such as a person with no tax election), and the register with a statement per person. Open a statement to see its lines. Fix a blocker, then calculate again; a changed input is calculated again for that person on its own.

<YouTube video="payroll-calculate-review-and-approve" title="Video of calculating a run" start={83} end={130} />

<YouTube video="payroll-calculate-review-and-approve" title="Video of blockers and warnings" start={130} end={173} />

<YouTube video="payroll-calculate-review-and-approve" title="Video of the register" start={173} end={206} />

<YouTube video="payroll-pay-statements" title="Video of reading a pay statement" start={80} end={142} />

## Approve

Choose **Submit for approval**. People who approve pay runs for the employer see **Approve** and **Reject**, with a **Note**, on the run's page; the person who prepared the run can't approve it unless **Settings** → **Payroll** allows it. Any change after the approval, such as a new input, returns the run to calculated: submit it again.

<YouTube video="payroll-calculate-review-and-approve" title="Video of submitting a run for approval" start={206} end={250} />

<YouTube video="payroll-calculate-review-and-approve" title="Video of rejecting and approving a run" start={250} end={294} />

**Cancel the run** removes its statements; a cancelled run can't be calculated again.

<YouTube video="payroll-calculate-review-and-approve" title="Video of cancelling a run" start={294} end={322} />

## Process and pay

<YouTube video="payroll-process-and-pay" title="Video overview of processing and paying a run" />

Once the run is approved, someone who processes pay runs for the employer chooses **Process and pay**. Each statement becomes final and gets a number, pay items with a goal (such as a loan) move toward it and keep what a cut left owed, and the hours the time clock locked are marked as paid. Net pay is paid as each person's pay profile splits it:

- a deposit row becomes a payment in **Disbursements** from the employer's funding account (choose it on the employer under **Funding account**). Make the bank file there, as for any other payment;
- a check row becomes a check in the **Check register**, on the same account, with the statement printed as the stub of the check. Print it there.

<YouTube video="payroll-process-and-pay" title="Video of processing a run" start={86} end={143} />

The processed run's page then shows **Next: send the pay**, with **Batch the deposits** and **Print the checks** to open those pages. A batch made with **Arrives** left empty arrives on the pay date.

<YouTube video="payroll-process-and-pay" title="Video of sending the pay" start={143} end={182} />

A deposit is paid by check when Banking's Direct Deposit is off and its Checks is on. Payroll has nothing of its own to turn on for either. An employer with no funding account is named on the run's page as soon as the run is calculated, so you can choose one before you process. When a payment can't be made, the run is **partly paid** and the statement shows why: fix it and choose **Pay what is left**.

Each person whose staff record has a user is told their statement is ready, by the notification center and the methods they chose (it holds no amount). **Download the stub** on a statement's page gives its PDF: a draft is marked DRAFT, and what the employer pays on top of pay (its taxes and contributions) is listed apart under **Paid by your employer**.

<YouTube video="payroll-pay-statements" title="Video of the pay stub" start={142} end={170} />

## Void or reissue

A final statement never changes. On its page, someone who voids pay statements for the employer can:

- **Reissue** a payment, such as a lost check: say why, and the old check is voided (or the deposit cancelled if it was not sent to the bank yet) and a new one is made;
- **Void** the statement: say why, and a reversing statement with the opposite amounts cancels it in the year's totals, its pay items go back, its time clock hours can be paid again and its checks and deposits are stopped where they have not gone out. Pay what is owed in a new run.

<YouTube video="payroll-process-and-pay" title="Video of reissuing a payment" start={205} end={233} />

<YouTube video="payroll-process-and-pay" title="Video of voiding a statement" start={233} end={276} />

## Take-home amounts, earlier weeks and retro pay

<YouTube video="payroll-pay-statements" title="Video of take-home amounts, earlier weeks and retro pay" />

- To pay a bonus as a take-home amount, open **A take-home amount, or an amount earned in earlier weeks** under the inputs, check **The amount is what the person takes home** and enter the amount: the run works out the gross so the taxes are paid on top. One such amount a person a run.

<YouTube video="payroll-pay-statements" title="Video of a take-home bonus" start={170} end={215} />
- For a bonus or commission earned in weeks already paid, enter **Earned from** and **Earned to**: the run also pays the overtime of those weeks again on the higher regular rate the amount gives.

<YouTube video="payroll-pay-statements" title="Video of an amount earned in earlier weeks" start={215} end={249} />
- When a pay rate or salary is raised back to a day already paid, the next regular run pays the difference for each earlier statement of the year as **retro pay**, once.

<YouTube video="payroll-pay-statements" title="Video of retro pay" start={249} end={290} />
- For a person marked **Paid a tipped wage** on their pay profile, a week whose cash wage and tips fall short of the minimum wage set under **Settings** → **Payroll** is made up with a **Tip credit make-up** line. Cash tips the person kept are entered on the **CTIPS** pay code: they are taxed but not paid.
- A pay schedule says how a salary is paid in a year with an extra pay date (27 every two weeks): the usual amount each time, or the year's salary divided by that year's pay dates.

## Reports, automation and history

The first video shows the payroll reports, subscriptions, the audit trail and pay history:

<YouTube video="payroll-reports-and-history" title="Video of payroll reports, subscriptions, the audit trail and pay history" />

The second shows pay runs on a schedule, events and tasks, the journal export, webhooks, deployment and the AI assistant:

<YouTube video="payroll-automation-and-deployment" title="Video of payroll automation and deployment" />

- **Reports** → **Workforce and payroll** has the Payroll Register, Payroll Summary, Cash Requirement, Deductions and Contributions, Labor Distribution and Year-to-date Earnings reports. Seeing a report needs **View pay runs**; exporting one, or attaching it to a subscription, needs **Export payroll data** as well. To email a report on a schedule, add a subscription under **Reports** → **Subscriptions**: its cards are **General** (a name and the report), **Schedule** and **Delivery** (who it is emailed to, and the file to attach). A subscription stops sending once the person who saved it may no longer view the report. The Payroll Cash Requirement and Payroll Summary widgets can go on the dashboard.

  Here are the reports and the subscriptions:

  <YouTube video="payroll-reports-and-history" title="Video of the payroll reports" start={94} end={160} />

  <YouTube video="payroll-reports-and-history" title="Video of subscriptions, the dashboard and the calendar" start={160} end={225} />
- Data pipelines read the **Payroll** data source (pay runs, statements, earnings, deductions, taxes, contributions, payments, year-to-date balances) for people who may view payroll reports, for example to send a file to an accounting system.
- **From other modules.** A regular run also takes, for its people and period: time off paid out on a balance (Workforce Time Off: the hours on the time-off type's pay code), tips cashiers declared when closing a register shift (Point of Sale: tips added on card are paid, cash tips kept are reported for tax), and commission on the orders a staff member made (Orders: their **Commission on sales** percent, set on the staff member's Pay card, of what the order came to after discounts and refunds). Each is paid once; voiding the statement gives it back. Statements show time-off balances as of the pay date.
- **Employee review.** With **Employees review their coming pay before the run is submitted** (**Settings** → **Payroll**), each employee with a user is told to look at their pay in My pay once the run is calculated. The register shows each answer (**Employee says it's right**, **Employee asked about it**, or **Pay changed since review**), the run lists open questions, and **Submit for approval** asks you to confirm while one is open.
- **AI assistant.** With **Payroll AI Tools** turned on (**Tools** → **Features**) and the AI Agent feature on, choose the tools **Explain my pay statement** and **What changed since the last pay run** under the **Capabilities** tab of an AI profile, in the category **Payroll**. People can then ask an assistant to explain their own pay statement, and payroll staff to say what changed in a pay run since the last one. Explaining a pay statement needs **View own pay**, because it explains the person's own. Asking about a pay run needs **View pay runs**, for every employer or for the employer of the run. Turn it on only if pay may go to your AI provider.

  Here is how the assistant is set up and asked:

  <YouTube video="payroll-automation-and-deployment" title="Video of the AI assistant" start={404} end={473} />
- **Payroll journal.** Under **Settings** → **Payroll**, **Journal accounts**, enter the ledger account of each kind of amount (net pay owed, wages expense, deductions payable, taxes payable and so on) and, if a pay code or a tax goes elsewhere, a row with its code and its accounts. Then run the **Payroll: export the payroll journal to a CSV file** recipe (**Tools** → **Recipes**): it adds a draft data pipeline that writes the journal, a row per pay date, account and department with the debit and the credit. Add how the file reaches your accounting system, publish it and schedule it. A voided statement reverses its entries.

  Here is how the journal is exported:

  <YouTube video="payroll-automation-and-deployment" title="Video of exporting the payroll journal" start={218} end={346} />
- The **Automation: open and calculate pay runs on schedule** recipe (**Tools** → **Recipes**) adds a workflow, turned off, that opens and calculates the period's run every weekday morning and submits it for approval; set its employer and pay schedule and turn it on.

  Here is how the workflow is set up:

  <YouTube video="payroll-automation-and-deployment" title="Video of pay runs on a schedule" start={91} end={172} />
- **Workflow events and tasks.** Under **Design** → **Workflows**, a workflow can start when a run is opened, calculated, submitted for approval, approved, rejected, processed, paid, failed or canceled; when a pay statement is issued or voided; when a pay profile changes; when a filing is prepared, filed or amended; when a year is closed or reopened; when a tax deposit is recorded; and on a garnishment order's creation, withholding, voided remittance or completion. The tasks are Open Pay Run, Add Pay Input, Calculate Pay Run, Submit Pay Run for Approval, Approve Pay Run, Reject Pay Run and Process Pay Run. Approve Pay Run and Reject Pay Run act as the person the workflow runs for, under the same approval rules as the run's page.
- **Webhooks and deployment.** Under **Settings** → **Webhooks**, the **Events** card of a webhook has a **Payroll** group: **Pay run approved**, **Pay run processed**, **Pay statement issued** and **Pay statement voided**. They carry ids and dates, never a person's pay. In a deployment plan (**Tools** → **Deployments**), the **Payroll** steps are Employers, Pay schedules, Pay codes, Pay profiles and pay items, Garnishment orders, Tax deposits and filings, and Pay history. Pay profiles leave the tax ids out unless you tick **Include the tax ids**.
- Pay dates show on the calendar: the runs of your employers, and each person's own pay dates on their calendar. People who manage payroll filings also see when the tax deposits and forms are due.
- **Audit trail.** Under **Settings** → **Audit trail**, the category **Payroll** lists **Tax ID shown**, **Tax ID changed**, **Tax election changed**, **Net pay split changed** and **Pay profile saved** (off by default: tick it to record it), and the pay run events **Pay run submitted**, **Pay run approved or rejected**, **Pay run processed**, **Pay run cancelled** and **Pay statement voided**. Each entry says who did it and when, with the run's or statement's number; none shows a person's pay.

  Here is how the audit trail is set up and read:

  <YouTube video="payroll-reports-and-history" title="Video of the audit trail" start={225} end={278} />
- To start the year's totals from another system, import its pay statements with the **Pay history** step of a recipe; they land in historical pay runs that can't be changed.

  Here is how pay history travels in a deployment plan:

  <YouTube video="payroll-reports-and-history" title="Video of pay history" start={278} end={336} />

