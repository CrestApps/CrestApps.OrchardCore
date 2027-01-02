using CrestApps.OrchardCore.Payroll.LocalTaxes.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Payroll.LocalTaxes.ViewModels;

/// <summary>
/// The fields of how a state's local tax codes are found.
/// </summary>
public class LocalTaxCodeRuleViewModel
{
    public string Jurisdiction { get; set; }

    public LocalTaxCodeSource Home { get; set; }

    public LocalTaxCodeSource Work { get; set; }

    public LocalTaxCodeSource Nonresident { get; set; }

    public string NonresidentCode { get; set; }

    public string NoMunicipalityCode { get; set; }

    public bool UnlistedHomeHasNoTax { get; set; }

    public bool HomeOfJanuary1 { get; set; }

    public string CountiesWithoutCodes { get; set; }

    public string CityOfCounty { get; set; }

    public string Places { get; set; }

    public DateOnly? FirstDay { get; set; }

    public DateOnly? LastDay { get; set; }

    public string Source { get; set; }

    [BindNever]
    public IReadOnlyList<SelectListItem> Sources { get; set; } = [];
}
