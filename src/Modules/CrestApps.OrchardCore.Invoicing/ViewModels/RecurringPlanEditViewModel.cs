using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// The editor of a recurring plan: the invoice editor's header and lines, with the schedule.
/// </summary>
public class RecurringPlanEditViewModel : InvoiceEditViewModel
{
    public string Name { get; set; }

    public string Frequency { get; set; } = "Monthly";

    public int Interval { get; set; } = 1;

    public string CustomRule { get; set; }

    public DateOnly StartDate { get; set; }

    public DateOnly? EndDate { get; set; }

    public int? MaxRuns { get; set; }

    public RecurringPlanMode Mode { get; set; }

    public decimal? PriceIncreasePercent { get; set; }

    public int? PriceIncreaseEveryRuns { get; set; }

    public bool BillUnbilledCharges { get; set; }

    public List<RecurringUsageChargeEditViewModel> UsageCharges { get; set; } = [];

    /// <summary>
    /// Gets or sets whether the page showed the usage charges, so a post that removes them all clears them; a page
    /// that did not show them (Invoicing Billing off) keeps them as they were.
    /// </summary>
    public bool UsageChargesShown { get; set; }

    /// <summary>
    /// Gets or sets the meters a usage charge can bill, or <see langword="null"/> when Invoicing Billing is off.
    /// </summary>
    public List<SelectListItem> Meters { get; set; }
}
