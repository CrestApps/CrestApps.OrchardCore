using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The fields of the pay a state counts differently.
/// </summary>
public class PayCodeStateRuleViewModel
{
    public string Jurisdiction { get; set; }

    public string Category { get; set; }

    public string FormBoxes { get; set; }

    public PayCodeTaxTreatment Treatment { get; set; }

    public bool EmployerContributions { get; set; }

    public DateOnly? FirstDay { get; set; }

    public DateOnly? LastDay { get; set; }

    public string Source { get; set; }

    public string SourcePage { get; set; }

    [BindNever]
    public IList<SelectListItem> Categories { get; set; } = [];
}
