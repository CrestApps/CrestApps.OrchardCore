using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics.ViewModels;

/// <summary>The filters of the insights list.</summary>
public class ProfessionalServicesInsightListOptions
{
    /// <summary>All the states but cleared.</summary>
    public const string AnyStatus = "Any";

    public string Status { get; set; }

    public string Kind { get; set; }

    [BindNever]
    public List<SelectListItem> Statuses { get; set; } = [];

    [BindNever]
    public List<SelectListItem> Kinds { get; set; } = [];
}
