namespace CrestApps.OrchardCore.Expenses;

static partial class ExpensesConstants
{
    /// <summary>
    /// The approval types Expenses registers with Approvals.
    /// </summary>
    public static class ApprovalTypes
    {
        /// <summary>
        /// A submitted expense report; items outside policy add a policy-exception stage.
        /// </summary>
        public const string ExpenseReport = "ExpenseReport";
    }
}
