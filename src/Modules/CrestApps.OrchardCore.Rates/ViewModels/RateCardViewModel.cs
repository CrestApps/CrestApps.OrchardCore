using CrestApps.OrchardCore.Rates.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Rates.ViewModels;

public class RateCardViewModel
{
    public string Name { get; set; }

    public string Description { get; set; }

    public string Currency { get; set; }

    // The scope kind and its record in one value: "Default", or "Party|Account:4k...".
    public string AppliesTo { get; set; }

    public DateOnly? EffectiveFrom { get; set; }

    public DateOnly? EffectiveTo { get; set; }

    public string DefaultRate { get; set; }

    [BindNever]
    public RateCardStatus Status { get; set; }

    [BindNever]
    public IList<SelectListItem> AppliesToOptions { get; set; } = [];

    // The managed currencies; null when there is none, and the currency is typed.
    [BindNever]
    public IReadOnlyList<SelectListItem> Currencies { get; set; }
}
