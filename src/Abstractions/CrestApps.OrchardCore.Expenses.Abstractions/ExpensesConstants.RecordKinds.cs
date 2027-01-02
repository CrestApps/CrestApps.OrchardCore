namespace CrestApps.OrchardCore.Expenses;

static partial class ExpensesConstants
{
    /// <summary>
    /// The record kinds of the expense records, for links, attachments, workflows and data sets.
    /// </summary>
    public static class RecordKinds
    {
        /// <summary>An expense report; receipts are attached to it.</summary>
        public const string ExpenseReport = "ExpenseReport";

        /// <summary>An expense category.</summary>
        public const string ExpenseCategory = "ExpenseCategory";

        /// <summary>An expense policy.</summary>
        public const string ExpensePolicy = "ExpensePolicy";

        /// <summary>A mileage rate.</summary>
        public const string MileageRate = "MileageRate";
    }
}
