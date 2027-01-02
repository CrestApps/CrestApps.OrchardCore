namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// The settings of the billing review tasks; each task uses the ones it has.
/// </summary>
public class BillingReviewTaskViewModel
{
    /// <summary>Gets or sets the billable items, by id, separated by commas.</summary>
    public string Items { get; set; }

    /// <summary>Gets or sets why.</summary>
    public string Reason { get; set; }

    /// <summary>Gets or sets a day, yyyy-MM-dd.</summary>
    public string Until { get; set; }

    /// <summary>Gets or sets the cut-off day, yyyy-MM-dd.</summary>
    public string CutOffDate { get; set; }

    /// <summary>Gets or sets the customer, as Kind:Id.</summary>
    public string Party { get; set; }
}
