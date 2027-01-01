using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Taxation.ViewModels;

/// <summary>
/// The fields of a tax a site is expected to have a rule for.
/// </summary>
public class IncomeTaxCoverageViewModel
{
    public string TaxCode { get; set; }

    public string Jurisdiction { get; set; }

    public string CollectedBy { get; set; }

    public string Category { get; set; }

    public bool ByPlaceOfWork { get; set; }

    public string ExceptJurisdictions { get; set; }

    public bool Optional { get; set; }

    public bool HasUnlistedPlaces { get; set; }

    public DateOnly? EffectiveFrom { get; set; }

    public DateOnly? EffectiveTo { get; set; }

    [BindNever]
    public IList<SelectListItem> Categories { get; set; } = [];
}
