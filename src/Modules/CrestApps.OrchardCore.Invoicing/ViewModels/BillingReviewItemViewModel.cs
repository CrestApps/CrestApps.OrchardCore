using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// The review page of one billable item: what it is, its history, and the adjustment form.
/// </summary>
public class BillingReviewItemViewModel
{
    [BindNever]
    public BillableItem Item { get; set; }

    [BindNever]
    public BillingReviewRow Row { get; set; }

    [BindNever]
    public bool CanAdjustRates { get; set; }

    [BindNever]
    public bool CanPost { get; set; }

    public decimal? Quantity { get; set; }

    public decimal? UnitPrice { get; set; }

    public string Description { get; set; }

    public string Reason { get; set; }

    public DateOnly? DeferUntil { get; set; }
}
