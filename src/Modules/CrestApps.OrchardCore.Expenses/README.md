# Expenses

Money people spend for work, claimed back and passed on: expense categories (amount, mileage or per diem), expense
policies (limits per item and per day, receipt rule, allowed currencies, by category and role), mileage rates by the day
they apply from, and expense reports with their expenses and receipts. Each expense is converted to the site's base
currency at the rate of its own day, checked against the policies and against the person's other expenses for a likely
duplicate, and kept with its receipt as an attachment of the report.

| Feature | ID |
| --- | --- |
| Expenses | `CrestApps.OrchardCore.Expenses` |
| Expense Billing | `CrestApps.OrchardCore.Expenses.Billing` |

- **Menus:** **My Work > Expenses** for the person who spends (`SubmitExpenses`); **Content > Expenses** (Expense
  Reports, Categories, Policies, Mileage Rates) for whoever approves, pays and sets the rules; **Settings > Expenses**.
- **Records:** `ExpenseReport` (its `ExpenseItem`s inside the document), `ExpenseCategory`, `ExpensePolicy`,
  `MileageRate`, in the `Expenses` collection.
- **Scope:** `IExpenseAccessService`: every report with `ViewAllExpenses`, one's own with `SubmitExpenses`; a report is
  changed only by its person while it is a draft or rejected. Receipts follow the same rule through an
  `IAttachmentAccessProvider` for the `ExpenseReport` owner kind.
- **Lifecycle:** a report is created, and numbered, when its **New Expense Report** form is saved. Draft, Submitted, Approved (some expenses can be rejected on the way), Rejected, Reimbursed. An expense
  outside policy is allowed only with a reason, and approving a report with one needs `ApproveExpensePolicyExceptions`.
  While a report waits in Approvals only its request decides it; withdrawing the request returns the report to a draft.
- **Charged to:** a customer, agreement or project the person who saves the expense may view (`ExpenseReferenceAccess`);
  a customer is always an account.
- **Extension points:** `IExpenseReportService`, `IExpensePolicyEvaluator`, `IExpenseObserver`.
- **Integrations:** Attachments (receipts), Exchange Rates (conversion on the expense's day), Approvals (the
  `ExpenseReport` approval type with a policy-exception stage), Invoicing billing review (Expense Billing: rebillable
  expenses become billable items once), Projects (`IProjectCostSource` actuals), Payroll (`IPayInputSource`
  reimbursement), Personal Data, recipes, deployments, workflows and the Expenses report data source.

See the Technical Manual page **Expenses** and the User Manual page **Claim and approve expenses**.
