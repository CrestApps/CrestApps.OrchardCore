---
sidebar_label: Claim and approve expenses
title: Claim and approve expenses
description: "Claim what you spent for work on an expense report with its receipts, submit it for approval, and, as an approver or finance, approve it, bill rebillable expenses to the customer and reimburse the person."
technical_manual:
  - modules/expenses
---

An **expense report** gathers what you spent for work: taxis, hotels, meals, mileage, per diem. You add each expense with its receipt and submit the report; an approver decides it; what the customer pays for is billed to them, and what you paid yourself is paid back to you.

| | |
| --- | --- |
| **Menu** | **My work** → **Expenses** for your own reports; **Content** → **Expenses** for approvers and finance |
| **Permission** | Submit expenses for your own; Approve expenses, Approve expense policy exceptions and View all expenses to decide others' reports; Manage expense policies for the rules |

<AskYourAdmin />

## Claim your expenses

1. Go to **My work** → **Expenses** and click **New expense report**. Give the report a **Title**, such as the trip or the month, and click **Create**. The report opens as a draft and takes its number; leaving the form without creating keeps nothing.
2. Under **Add expense**, enter the **Day**, the **Category**, a description, the merchant, the amount and its currency (chosen from a list when Products manages currencies). For mileage, enter the distance in **Distance or days**; for a per diem, the number of days. The amount is worked out for you, in the currency of the mileage rate or, for a per diem, in the site's base currency.
3. Choose **Paid by**: **Me (reimbursed)** when you paid and want it back, **Company card** when the company paid.
4. To pass the expense on to a customer, tick **Bill to the customer** and choose the **Project**, the **Agreement** or the **Customer** with its picker. You can only choose records you can view.
5. Attach the **Receipt** (a photo or a PDF) and click **Save expense**.
6. When the report is complete, click **Submit for approval**.

An expense in another currency is converted at the rate of its own day. An expense that breaks a policy, such as a meal over the daily limit or a missing receipt, is marked, such as **Over the daily limit** or **Receipt missing**: explain it in **Reason, if outside policy**. While the report is a draft (or was rejected), select **Edit** next to a saved expense to change it, or **Explain** next to one outside policy without a reason; leave **Receipt** empty to keep the receipt already attached. An expense that looks like one you already claimed (same amount, currency and merchant on a nearby day) is marked **Possible duplicate**; check it before you submit.

You can change a report while it is a draft, or after it is rejected and before you submit it again. A submitted report says at the top of its page where it is decided. If it waits in **Approvals** and you need to change it, click **Open approval**, then **Withdraw**: the report becomes a draft again, and you submit it again when it is ready.

## Approve a report

When the site uses Approvals, a submitted report waits in **Approvals**: its page says so and links to the request. It can't be decided anywhere else while it waits. Open it, check the expenses and receipts, and approve or reject it there. If the report has expenses outside policy, a second stage asks someone who can approve policy exceptions. You can never approve your own report.

Without an approval policy for expense reports, approvers decide on the report's page: tick **Reject** next to any expense you won't accept and click **Approve**, or enter a reason and click **Reject report**.

## What happens when a report is approved

- **Billed to the customer.** Each approved expense marked **Bill to the customer** goes to **Commerce** → **Billing review**, once, at cost plus the markup of the customer's agreement (set on the agreement's **Expenses** card) or else of the category. Expenses on a fixed-price agreement or project, or on a project that is not billable, are not billed.
- **Project costs.** Expenses on a project count in the project's actual costs.
- **Paid back.** What you paid personally is offered to the next pay run as a reimbursement when the site runs payroll, in the currency your employer pays you in. If the site has no exchange rate for that currency, the report waits until finance adds one under **Exchange rates**. Otherwise, finance goes to **Content** → **Expenses** → **Expense reports**, clicks **Export reimbursements** to download what to pay, pays it, then ticks the reports, chooses **Mark reimbursed** from the list's **Actions** menu, enters the payment reference in the dialog and clicks **Mark reimbursed**.

## Set the rules

Under **Content** → **Expenses**:

- **Categories**: what people can claim, how each is priced (an amount, mileage or a daily allowance), whether it is billable by default, when it needs a receipt, its markup when billed and its tax category.
- **Policies**: limits per expense and per day, when a receipt is required and which currencies are allowed, for a category or every category and for some roles or everyone.
- **Mileage rates**: the rate per kilometer or mile from a day; each trip is priced at the rate of its day.

**Settings** → **Expenses** sets the pay code reimbursements are paid on and how many days apart two expenses still count as possible duplicates.
