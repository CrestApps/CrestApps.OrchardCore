using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// The search, filters and bulk action of the billing review queue.
/// </summary>
public class BillingReviewIndexOptions
{
    public string Search { get; set; }

    /// <summary>
    /// Gets or sets the states shown: <c>Open</c> (waiting and approved, the default), a <see cref="BillableReviewState"/>
    /// name, or <c>All</c>.
    /// </summary>
    public string State { get; set; }

    /// <summary>
    /// Gets or sets the customer, as <c>Kind:Id</c>.
    /// </summary>
    public string Party { get; set; }

    public string Agreement { get; set; }

    public string Project { get; set; }

    public string Source { get; set; }

    /// <summary>
    /// Gets or sets the month, as <c>yyyy-MM</c>.
    /// </summary>
    public string Period { get; set; }

    public string BulkAction { get; set; }

    /// <summary>
    /// Gets or sets why, for a bulk action that records a reason.
    /// </summary>
    public string Reason { get; set; }

    [BindNever]
    public List<SelectListItem> States { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Parties { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Agreements { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Projects { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Sources { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Periods { get; set; } = [];

    [BindNever]
    public List<SelectListItem> BulkActions { get; set; } = [];
}
