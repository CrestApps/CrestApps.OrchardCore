using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.Services;

/// <summary>
/// A page of the billing review queue.
/// </summary>
public sealed class BillingReviewPage
{
    /// <summary>
    /// Gets or sets the items on the page.
    /// </summary>
    public IReadOnlyList<BillableItem> Items { get; set; } = [];

    /// <summary>
    /// Gets or sets how many items match in all.
    /// </summary>
    public int Count { get; set; }
}
