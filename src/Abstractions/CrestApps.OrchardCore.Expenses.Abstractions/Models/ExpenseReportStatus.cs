namespace CrestApps.OrchardCore.Expenses.Models;

/// <summary>
/// Where an expense report stands.
/// </summary>
public enum ExpenseReportStatus
{
    /// <summary>Being written; its person may change it.</summary>
    Draft,

    /// <summary>Waiting for approval.</summary>
    Submitted,

    /// <summary>Approved: billed on, costed and reimbursed.</summary>
    Approved,

    /// <summary>Rejected; its person may change and submit it again.</summary>
    Rejected,

    /// <summary>Approved and paid back.</summary>
    Reimbursed,
}
