namespace CrestApps.OrchardCore.Expenses.Models;

/// <summary>
/// Where an item of an approved or rejected report stands: a report can be approved with some items rejected.
/// </summary>
public enum ExpenseItemStatus
{
    /// <summary>Decided with its report.</summary>
    Pending,

    /// <summary>Approved.</summary>
    Approved,

    /// <summary>Rejected: not billed, costed or paid back.</summary>
    Rejected,
}
