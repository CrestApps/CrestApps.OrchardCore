using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// A row of the billing review queue: the item and the names of what it is for.
/// </summary>
public sealed class BillingReviewRow
{
    public BillableItem Item { get; set; }

    public string AgreementTitle { get; set; }

    public string ProjectTitle { get; set; }

    public string SubjectTitle { get; set; }

    public string SubjectUrl { get; set; }

    public bool CanPost { get; set; }
}
