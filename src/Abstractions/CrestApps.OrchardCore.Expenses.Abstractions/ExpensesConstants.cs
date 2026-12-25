namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// The shared constant values of the Expenses building block (plan M14).
/// </summary>
public static class ExpensesConstants
{
    /// <summary>
    /// The YesSql collection the expense records are stored in.
    /// </summary>
    public const string CollectionName = "Expenses";

    /// <summary>
    /// The identifier of the site settings group of the expense settings.
    /// </summary>
    public const string SettingsGroupId = "expenses";

    /// <summary>
    /// The number series of expense reports, such as EXP-00042.
    /// </summary>
    public const string ReportNumberSeries = "Expenses.Report";

    /// <summary>
    /// The source type of the billable items an approved rebillable expense makes; their source id is
    /// <c>{reportId}:{itemId}</c>.
    /// </summary>
    public const string BillableSourceType = "Expense";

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

    /// <summary>
    /// The recipe and deployment steps of the expense records.
    /// </summary>
    public static class RecipeSteps
    {
        /// <summary>The expense categories step.</summary>
        public const string Categories = "ExpenseCategories";

        /// <summary>The expense policies step.</summary>
        public const string Policies = "ExpensePolicies";

        /// <summary>The mileage rates step.</summary>
        public const string MileageRates = "MileageRates";

        /// <summary>The expense reports step.</summary>
        public const string Reports = "ExpenseReports";
    }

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
