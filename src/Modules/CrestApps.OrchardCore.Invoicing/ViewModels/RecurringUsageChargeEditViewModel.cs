using CrestApps.OrchardCore.Invoicing.Models;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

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
