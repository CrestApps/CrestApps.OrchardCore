using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Invoicing.ViewModels;

/// <summary>
/// The editor of a posting rule.
/// </summary>
public class BillingPostingRuleViewModel
{
    public string Name { get; set; }

    public string Description { get; set; }

    public string SourceType { get; set; }

    public decimal? MaximumAmount { get; set; }

    public bool PostImmediately { get; set; }

    public bool Enabled { get; set; }

    [BindNever]
    public List<SelectListItem> Sources { get; set; } = [];
}
