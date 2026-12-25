using OrchardCore.Localization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// The permissions of the Expenses building block (plan M14 I).
/// </summary>
public static class ExpensesPermissions
{
    /// <summary>
    /// Create, change and submit one's own expense reports, and attach their receipts.
    /// </summary>
    public static readonly Permission SubmitExpenses = new(
        "SubmitExpenses",
        LocalizationSource.Create("Submit own expenses", typeof(ExpensesPermissions)));

    /// <summary>
    /// Approve or reject expense reports, when Approvals has no policy for them or as their approver.
    /// </summary>
    public static readonly Permission ApproveExpenses = new(
        "ApproveExpenses",
        LocalizationSource.Create("Approve expenses", typeof(ExpensesPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// Approve expense items outside policy: the approvers of the policy-exception stage.
    /// </summary>
    public static readonly Permission ApproveExpensePolicyExceptions = new(
        "ApproveExpensePolicyExceptions",
        LocalizationSource.Create("Approve expense policy exceptions", typeof(ExpensesPermissions)),
        isSecurityCritical: true);

    /// <summary>
    /// Manage expense categories, policies and mileage rates.
    /// </summary>
    public static readonly Permission ManageExpensePolicies = new(
        "ManageExpensePolicies",
        LocalizationSource.Create("Manage expense categories, policies and mileage rates", typeof(ExpensesPermissions)));

    /// <summary>
    /// See every expense report and its receipts, record reimbursements and export them. Implied by approving.
    /// </summary>
    public static readonly Permission ViewAllExpenses = new(
        "ViewAllExpenses",
        LocalizationSource.Create("View all expenses", typeof(ExpensesPermissions)),
        [ApproveExpenses, ApproveExpensePolicyExceptions]);

    /// <summary>
    /// Every permission, in the order they are listed.
    /// </summary>
    public static IReadOnlyList<Permission> All { get; } =
    [
        SubmitExpenses,
        ViewAllExpenses,
        ApproveExpenses,
        ApproveExpensePolicyExceptions,
        ManageExpensePolicies,
    ];
}
