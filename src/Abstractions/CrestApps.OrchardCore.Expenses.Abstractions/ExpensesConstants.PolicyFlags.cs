namespace CrestApps.OrchardCore.Expenses;

static partial class ExpensesConstants
{
    /// <summary>
    /// The findings the policy evaluator reports on an expense item.
    /// </summary>
    public static class PolicyFlags
    {
        /// <summary>The item is over its policy's limit per item.</summary>
        public const string OverItemLimit = "OverItemLimit";

        /// <summary>The day's items of the category are over the policy's limit per day.</summary>
        public const string OverDailyLimit = "OverDailyLimit";

        /// <summary>The item has no receipt though its amount needs one.</summary>
        public const string ReceiptMissing = "ReceiptMissing";

        /// <summary>The item's currency is not one the policy allows.</summary>
        public const string CurrencyNotAllowed = "CurrencyNotAllowed";
    }
}
