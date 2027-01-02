# ASVS 5.0 L2: Expenses

WP16-T02. Module: `CrestApps.OrchardCore.Expenses` (expense reports, receipts, mileage, policies, approvals through Approvals). Threat model: [billing and accounting](../threat-model-billing-and-accounting.md). How to read: [README](README.md).

| Requirement | Status | Proof |
| --- | --- | --- |
| `v5.0.0-2.2.1` Input checked against business rules (policy, mileage rate in force, duplicates) | Proven | `CrestApps.OrchardCore.Tests.Expenses.ExpenseReportTests.Policy_RequiresJustification`, `CrestApps.OrchardCore.Tests.Expenses.ExpenseReportTests.Mileage_PricedFromRateInForce_AndDuplicateFlagged`, `CrestApps.OrchardCore.Tests.Expenses.ExpenseOutputTests.ForeignCurrency_OnExpenseDate` |
| `v5.0.0-2.3.1` Steps in order (a policy exception adds an approval stage) | Proven | `CrestApps.OrchardCore.Tests.Expenses.ExpenseOutputTests.PolicyException_AddsApprovalStage`, `CrestApps.OrchardCore.ProfessionalServices.PlaywrightTests.ExpensesW9Tests.SubmitFromMyExpenses_ApproveInApprovals_ReadyToReimburse` |
| `v5.0.0-2.3.1` Steps in order (a pending request is the only way to decide; a withdrawn one leaves nothing to approve) | Proven | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ExpenseDecisionTests.PendingRequest_IsNotDecidedPast`, `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ExpenseDecisionTests.WithdrawnRequest_LeavesNothingToApprove_AndTheReportIsSubmittedAgain`, `CrestApps.OrchardCore.Tests.Expenses.ExpenseReportDecisionTests.WorkflowTasks_WhileARequestIsPending_AreRefused_AndDecideNothing` |
| `v5.0.0-2.3.3` Once, under concurrency (two decisions at once leave one result) | Proven | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ExpenseDecisionTests.ApproveAndRejectAtOnce_LeaveOneResult`, `CrestApps.OrchardCore.Tests.Expenses.ExpenseReportDecisionTests.Approve_AfterTheReportWasRejectedMeanwhile_IsRefused_AndTheRejectionStands` |
| `v5.0.0-8.2.2` Data-level access (the customer, agreement and project an expense is charged to) | Proven | `CrestApps.OrchardCore.ProfessionalServices.IntegrationTests.ExpenseReferenceTests.PostedReference_IsTakenOnlyWhenThePersonMayViewIt`, `CrestApps.OrchardCore.Tests.Expenses.ExpenseReferenceAccessTests.SaveItem_ChargedToWhatThePersonCantView_SavesNothing_AndForgetsTheIds` |
| `v5.0.0-8.2.2` Data-level access (receipts) | Proven | `CrestApps.OrchardCore.Tests.Expenses.ExpenseReportTests.Receipt_AccessDeniedToOthers` |
| `v5.0.0-8.2.2` Data-level access (data sets: own reports; everyone's only with View All Expenses) | Proven (gap G12) | `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.NoUser_SeesAnotherAccountsRecords` (probe "Expenses: expense reports data set"), `CrestApps.OrchardCore.Tests.Architecture.Isolation.IsolationTests.PermissionScopedDataSet_ShowsNothingWithoutItsPermission` (probe "Expenses: expenses data set") |
| `v5.0.0-4.x`, `v5.0.0-5.x` Receipt upload | Platform (attachments) | [platform.md](platform.md#v5-file-handling-attachments) |
| `v5.0.0-2.2.1` Receipts read by AI are checked | See [ai-suggestions.md](ai-suggestions.md) | `CrestApps.OrchardCore.Tests.AISuggestions.Evaluation.ReceiptExtractionEvaluationTests.Read_RefusesAnAnswerWithoutATotal_AndAnyBadCurrency` |
| `v5.0.0-16.2.1`, `v5.0.0-16.3.x` Expense reports in the Audit Trail | Proven: added, changed, removed, submitted, approved, rejected and reimbursed (gap G6) | `CrestApps.OrchardCore.Tests.AuditTrail.ProfessionalServicesAuditTrailEventsTests.ExpenseReports_RecordAddChangeRemoveAndEachDecision` |

## Unproven

| Requirement | Plan |
| --- | --- |
| `v5.0.0-8.2.1` expense admin actions refuse users without the permission | Controller tests for submit, approve and reimburse |
| `v5.0.0-2.3.3` reimbursement posted once | Integration test that a reimbursement run twice pays each report once |
