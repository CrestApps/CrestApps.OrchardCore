namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// The shared constant values of the Expenses building block (plan M14).
/// </summary>
public static partial class ExpensesConstants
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
}
