namespace CrestApps.OrchardCore.Expenses.Models;

/// <summary>
/// The expense terms of an agreement, kept on it by the Expenses Billing bridge: whether expenses charged to it are
/// billed, and the percent added to their cost.
/// </summary>
public sealed class AgreementExpenseTerms
{
    /// <summary>
    /// Gets or sets whether expenses charged to the agreement are billed to its account; a fixed-price agreement bills
    /// none whatever this says.
    /// </summary>
    public bool Billable { get; set; } = true;

    /// <summary>
    /// Gets or sets the percent added to an expense's cost to bill it, such as 10.
    /// </summary>
    public decimal MarkupPercent { get; set; }
}
