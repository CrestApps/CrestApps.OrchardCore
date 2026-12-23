namespace CrestApps.OrchardCore.Agreements.Invoicing.Models;

/// <summary>
/// Something an agreement comes to that isn't billed, and why.
/// </summary>
public sealed class AgreementBillingSkipped
{
    /// <summary>
    /// Gets or sets what it is, such as a recurring line or a milestone.
    /// </summary>
    public string Description { get; set; }

    /// <summary>
    /// Gets or sets why it isn't billed.
    /// </summary>
    public AgreementBillingSkipReason Reason { get; set; }

    /// <summary>
    /// Gets or sets the hours past what is included, or <see langword="null"/> when it isn't about hours.
    /// </summary>
    public decimal? Hours { get; set; }

    /// <summary>
    /// Gets or sets how often it was due.
    /// </summary>
    public int Count { get; set; }

    /// <summary>
    /// Gets or sets the day it was last due.
    /// </summary>
    public DateOnly LastDueDate { get; set; }
}
