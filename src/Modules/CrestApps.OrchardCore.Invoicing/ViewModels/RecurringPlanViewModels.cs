using CrestApps.OrchardCore.Invoicing.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using OrchardCore.Admin;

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

/// <summary>
/// A usage charge in the plan's editor, with its price tiers (a charge without a meter and a tier without a price are
/// left out on save).
/// </summary>
public class RecurringUsageChargeEditViewModel
{
    public string MeterId { get; set; }

    public string Name { get; set; }

    public UsageTierMode TierMode { get; set; }

    public string TaxCategoryCode { get; set; }

    public List<UsageTierEditViewModel> Tiers { get; set; } = [];
}

/// <summary>
/// A price tier row of a usage charge.
/// </summary>
public class UsageTierEditViewModel
{
    public decimal? UpTo { get; set; }

    public decimal? UnitPrice { get; set; }
}

/// <summary>
/// One usage charge row of the plan's editor, drawn for a saved charge and for the repeater's template.
/// </summary>
/// <param name="Key">The row's key in the posted list.</param>
/// <param name="Number">The charge's number on the page, from 1; 0 for a new charge.</param>
/// <param name="Charge">The charge.</param>
/// <param name="Meters">The meters a charge can bill.</param>
/// <param name="TierToken">The key a new tier row's template carries: the repeater's own for a saved charge, another for
/// the template of a new charge, which the page turns into the repeater's once the charge is added.</param>
public sealed record RecurringUsageChargeRow(string Key, int Number, RecurringUsageChargeEditViewModel Charge, IReadOnlyList<SelectListItem> Meters, string TierToken);

/// <summary>
/// One price tier row of a usage charge in the plan's editor.
/// </summary>
/// <param name="ChargeKey">The key of the charge it belongs to.</param>
/// <param name="Key">The row's key in the charge's tiers.</param>
/// <param name="Tier">The tier.</param>
public sealed record RecurringUsageTierRow(string ChargeKey, string Key, UsageTierEditViewModel Tier);

public class RecurringPlansAdminIndexOptions
{
    public string Search { get; set; }

    public RecurringPlanStatus? Status { get; set; }

    public List<SelectListItem> Statuses { get; set; }
}

public class RecurringPlansAdminIndexViewModel
{
    public RecurringPlansAdminIndexOptions Options { get; set; } = new();

    public AdminListContext List { get; set; }

    public bool CanCreate { get; set; }
}

public class RecurringPlanRowViewModel
{
    public RecurringPlan Plan { get; set; }

    public bool CanEdit { get; set; }
}

public class RecurringPlanDetailViewModel
{
    public RecurringPlan Plan { get; set; }

    public IReadOnlyList<DateOnly> Upcoming { get; set; } = [];

    public bool CanManage { get; set; }

    /// <summary>
    /// Gets or sets whether another feature decides what the plan bills, so the plan is only run here, never changed.
    /// </summary>
    public bool IsManagedElsewhere { get; set; }

    /// <summary>
    /// Gets or sets the names and units of the meters the plan's usage charges bill, by id.
    /// </summary>
    public IReadOnlyDictionary<string, UsageMeter> Meters { get; set; } = new Dictionary<string, UsageMeter>();
}
