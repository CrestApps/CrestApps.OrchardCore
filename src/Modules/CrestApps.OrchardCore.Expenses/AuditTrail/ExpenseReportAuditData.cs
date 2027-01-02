namespace CrestApps.OrchardCore.Expenses.AuditTrail;

/// <summary>
/// What the Audit Trail keeps of an expense report event.
/// </summary>
public sealed class ExpenseReportAuditData
{
    /// <summary>Gets or sets the report's number.</summary>
    public string Number { get; set; }

    /// <summary>Gets or sets the report's title.</summary>
    public string Title { get; set; }

    /// <summary>Gets or sets the user whose report it is.</summary>
    public string OwnerUserId { get; set; }

    /// <summary>Gets or sets the report's status after the change.</summary>
    public string Status { get; set; }

    /// <summary>Gets or sets the report's currency.</summary>
    public string Currency { get; set; }

    /// <summary>Gets or sets the report's total, in its currency.</summary>
    public decimal Total { get; set; }

    /// <summary>Gets or sets who decided the report, for a decision.</summary>
    public string DecidedBy { get; set; }

    /// <summary>Gets or sets the reason of a rejection, or the reference of a reimbursement.</summary>
    public string Detail { get; set; }
}
