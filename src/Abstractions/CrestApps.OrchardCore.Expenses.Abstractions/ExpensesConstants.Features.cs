namespace CrestApps.OrchardCore.Expenses;

static partial class ExpensesConstants
{
    /// <summary>
    /// The feature identifiers of the Expenses module.
    /// </summary>
    public static class Features
    {
        /// <summary>
        /// Expense categories, policies, mileage rates, expense reports with receipts, and their approval.
        /// </summary>
        public const string Expenses = "CrestApps.OrchardCore.Expenses";

        /// <summary>
        /// The bridge to Invoicing: approved rebillable expenses become billable items for billing review.
        /// </summary>
        public const string Billing = "CrestApps.OrchardCore.Expenses.Billing";
    }
}
