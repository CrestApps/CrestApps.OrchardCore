---
sidebar_label: Expenses
title: Expenses
description: "Expense reports with receipts, categories (amount, mileage, per diem), policies, mileage rates, currency conversion on the expense's day, duplicate warnings, approval through Approvals with a policy-exception stage, and outputs to billing review, project actuals and payroll reimbursement."
user_manual:
  - user-manual/finance/expenses
---

| Feature | Feature ID | What it adds |
| --- | --- | --- |
| **Expenses** | `CrestApps.OrchardCore.Expenses` | Expense categories, policies, mileage rates and expense reports, receipts as attachments, the **My work** → **Expenses** and **Content** → **Expenses** pages, **Settings** → **Expenses**, the `ExpenseReport` approval type (with Approvals), project actuals (with Projects), reimbursement through payroll (with Payroll), the reimbursement export, personal data, recipe and deployment steps, workflow events and tasks, and the Expenses report data source. |
| **Expense Billing** | `CrestApps.OrchardCore.Expenses.Billing` | Rebillable expenses: an approved billable expense becomes one billable item for billing review, and an agreement's **Expenses** card says whether its expenses are billed and at what markup. Depends on Expenses and Invoicing Billing; the agreement card appears when Agreements is on. |

Expenses is the building block for money people spend for work and claim back or pass on. It owns the expense report; receipts are Attachments, rates are Exchange Rates, approval is Approvals, billing is Invoicing's billing review, actuals are Projects' cost sources and reimbursement is a Payroll pay input. It keeps none of those itself.

## Records

All in the `Expenses` collection, as catalogs (`ICatalogManager<T>`):

- `ExpenseCategory` (`ExpenseCategoryIndex`): name, kind (`Amount`, `Mileage` priced from the mileage rate in the rate's currency, `DailyAllowance` priced from its daily allowance in the base currency, whatever currency was picked), GL code, tax category, billable by default, receipt required above, markup percent when rebilled, enabled.
- `ExpensePolicy` (`ExpensePolicyIndex`): a category (or every category), roles (or everyone), limit per item, limit per day, receipt required above, allowed currencies, enabled. Amounts are in the site's base currency.
- `MileageRate` (`MileageRateIndex`): rate per unit (`km` or `mi`) and currency from a day; the rate of an expense's day prices it.
- `ExpenseReport` (`ExpenseReportIndex`, and `ExpenseItemIndex` with one row per expense): number (number series `Expenses.Report`), person, title, status (`Draft`, `Submitted`, `Approved`, `Rejected`, `Reimbursed`), currency, total and reimbursable, policy exceptions, and its `ExpenseItem`s: day, category, description, merchant, amount and currency, quantity (distance or days), payment method (personal or company card), billable with the account, agreement or project, receipt attachment, justification, converted amount and rate, policy flags, duplicate warning, approval state, and the billable item that bills it.

## Rules

`IExpenseReportService` (`DefaultExpenseReportService`) is the only writer of reports. Each change runs under the report's lock on a fresh read of it (`LockedChanges.ChangeLockedAsync`) and is saved before the lock is released, so of two decisions made at once one counts and the other is refused; `IExpenseObserver`s hear it after the save.

- **New reports.** **New expense report** (`/Admin/my-work/expenses/create`) opens a form for the report's title. The report is created, and takes its number, only when the form is saved, so a form left without saving keeps nothing.

- **Currency.** Each expense is converted to the report's currency (the site's base currency, else the first expense's) at the rate of the expense's own day (`IExchangeRateService.GetRateAsync`). An expense in a currency with no rate on or before its day is refused.
- **Policy.** `IExpensePolicyEvaluator` flags an expense over the item or daily limit, without a required receipt, or in a currency not allowed. A flagged expense needs a justification, and the report then has policy exceptions.
- **Duplicates.** An expense with the same amount and currency as another of the person's, the same merchant when both name one, and a day within the duplicate window (**Settings** → **Expenses**, in days; 0, the same day, by default) is saved with a warning naming the other; it is not refused.
- **Receipts.** A receipt is an attachment of the report (`IAttachmentService`, owner kind `ExpenseReport`). `ExpenseReceiptAccess` lets those who can see the report read it, and no one else.
- **Scope.** `IExpenseAccessService`: `ViewAllExpenses` sees every report, `SubmitExpenses` one's own. Only the person changes a draft or rejected report.
- **Customer, agreement and project.** An expense is charged only to records the person who saves it may view: `ExpenseReferenceAccess` asks the record source of the agreement or project (`IRecordSource.CanViewAsync`), and for a customer checks that the content item is an account (`IAccountContentTypeProvider`) the person may view. A record that is missing and one that is hidden get the same answer, and the form forgets the id, so no picker names it. An expense keeps what it is already charged to.

## Approval

With Approvals on, the `ExpenseReport` approval type (`ExpenseReportApprovalTypeHandler`) asks for a decision when a report is submitted, with the report's total as the amount, so policies can route by amount. The report's person is a subject of the request and can't decide it. When the report has policy exceptions, a **Policy exceptions** stage is added after the policy's stages for whoever has `ApproveExpensePolicyExceptions`. Approving or rejecting the request approves or rejects the report. Withdrawing it returns the report to a draft (`IExpenseReportService.WithdrawAsync`), so nothing is left to approve and the person can change and submit it again; a cancellation of an older submission's request, or one that arrives after the decision, changes nothing. While the report's request is pending, only Approvals decides the report: `ApproveAsync` and `RejectAsync` refuse, whether the report's page, a workflow task or other code calls them, so no stage is skipped. The report's page says where the decision is made. An e-mailed decision link for the type asks the approver to sign in first (`RequireSignedInDecision`). When no policy serves the type, a person with `ApproveExpenses` decides on the report's page, and approving a report with exceptions there also needs `ApproveExpensePolicyExceptions`. The Professional Services recipe adds the **Expense reports** policy (`ExpenseReportApproval`).

## Outputs

An approved report gives each approved expense to what uses it, once:

- **Billing (Expense Billing).** `ExpenseBiller` makes one `BillableItem` per approved billable expense (source type `Expense`, a deterministic id from the report and expense, kind Expense) for the account of the agreement, else the project, else the expense, in the agreement's or project's currency when the expense was spent in it, at the agreement's markup, else the category's. Expenses on a fixed-price agreement or project, or on an agreement whose **Expenses** card says they are not billed, are not billed. The item goes to billing review like any other; Expenses registers no billing source of its own, so an expense is offered once. The billable item's id is kept on the expense.
- **Agreement profitability (with Agreements).** `ExpenseAgreementProfitabilitySource` (`IAgreementProfitabilitySource`) gives each approved expense of the agreement, or of a project whose agreement it is, as a cost on the day of the expense, once.
- **Project actuals (with Projects).** `ProjectExpenseCostSource` (`IProjectCostSource`) gives each approved expense with a project as an expense cost (source kind `ExpenseItem`).
- **Reimbursement (with Payroll).** `ExpenseReimbursementPayInputSource` (`IPayInputSource`, source kind `ExpenseReport`) offers an approved report's reimbursable amount (what was paid personally) on the pay code chosen in **Settings** → **Expenses**, else the first enabled reimbursement pay code. The amount is converted to the employer's currency at the exchange rate of the day the report was approved. While no such rate is known, the report isn't offered and a warning in the site's log names it and the missing rate; it stays approved and is offered once the rate is added. A pay run that takes it marks the report reimbursed; voiding the run gives it back.
- **Reimbursement export.** **Content** → **Expenses** → **Expense reports** → **Export reimbursements** downloads a CSV of approved reports to reimburse, for sites that pay outside payroll; **Mark reimbursed** then closes them.

## Admin pages

| Page | URL | Permission |
| --- | --- | --- |
| My Expenses | `/Admin/my-work/expenses` | `SubmitExpenses` |
| An expense report | `/Admin/expenses/report/{id}` | the report's person, or `ViewAllExpenses` |
| Expense Reports | `/Admin/expenses/reports` | `ViewAllExpenses` |
| Reimbursement export | `/Admin/expenses/reports/reimbursements.csv` | `ApproveExpenses` |
| Categories, Policies, Mileage Rates | `/Admin/expenses/categories`, `/Admin/expenses/policies`, `/Admin/expenses/mileage-rates` | `ManageExpensePolicies` |
| Expenses settings | **Settings** → **Expenses** | `ManageExpensePolicies` |

## Permissions

| Permission | Lets a person |
| --- | --- |
| `SubmitExpenses` | Claim their own expenses |
| `ApproveExpenses` | Approve or reject others' reports and mark them reimbursed |
| `ApproveExpensePolicyExceptions` | Approve reports with expenses outside policy |
| `ManageExpensePolicies` | Manage categories, policies, mileage rates and settings |
| `ViewAllExpenses` | See every report |

## Recipes, deployment and workflows

Recipe and deployment steps, each with a schema: `ExpenseCategories`, `ExpensePolicies`, `MileageRates` and `ExpenseReports`. Workflow events: Expense Report Submitted, Approved, Rejected and Reimbursed, Expense Category Changed, Expense Policy Changed and Mileage Rate Changed. Workflow tasks: Approve Expense Report, Reject Expense Report, Mark Expense Report Reimbursed, Set Expense Category Enabled and Add Mileage Rate. Approve Expense Report and Reject Expense Report end with **Refused** while the report waits in Approvals.

## Reports and personal data

The **Expenses** report data source has **Expense reports** (scoped like the pages) and **Expense items** (needs `ViewAllExpenses`). `ExpensePersonalDataContributor` exports a person's reports and expenses and, when anonymizing, replaces their name and clears titles, descriptions, justifications and rejection reasons.

## Extending

- `IExpenseObserver`: hear a report submitted, approved, rejected or reimbursed, after the save.
- `IExpensePolicyEvaluator`: replace how expenses are checked.
- `IExpenseReportService`: create, change, submit, decide and reimburse reports from code.

## Audit Trail

With Orchard Core's Audit Trail on, the **Expenses** category records expense reports added, changed and removed, and each submission, approval, rejection and reimbursement.
