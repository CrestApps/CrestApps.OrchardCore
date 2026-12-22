namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// Something an agreement had due before the first day it is billed from, so it isn't billed.
/// </summary>
public sealed class AgreementBillingSkipped
{
    /// <summary>
    /// Gets or sets what it is, such as a recurring line or a milestone.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets how often it was due.
    /// </summary>
    public int Count { get; set; }

    /// <summary>
    /// Gets or sets the day it was last due.
    /// </summary>
    public DateOnly LastDueDate { get; set; }
}
