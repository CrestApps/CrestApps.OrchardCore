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

public class RateCardGridViewModel
{
    public IList<RateGridCell> Cells { get; set; } = [];

    [BindNever]
    public IList<RateGridAxis> Roles { get; set; } = [];

    [BindNever]
    public IList<RateGridAxis> Stages { get; set; } = [];

    [BindNever]
    public string Currency { get; set; }
}

public class RateGridCell
{
    public string RoleId { get; set; }

    public string StageId { get; set; }

    public RateLineKind Kind { get; set; }

    public string Value { get; set; }
}

public sealed record RateGridAxis(string Id, string Name, bool Inactive);

public class RateCardSummaryViewModel
{
    public RateCard Card { get; set; }

    public string Scope { get; set; }
}
