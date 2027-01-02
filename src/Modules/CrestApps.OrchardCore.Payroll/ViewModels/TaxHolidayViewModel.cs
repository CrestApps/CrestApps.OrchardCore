using CrestApps.OrchardCore.Payroll.Models;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The fields of a legal holiday that moves a tax deposit.
/// </summary>
public class TaxHolidayViewModel
{
    public string Calendar { get; set; }

    public string Name { get; set; }

    public int Month { get; set; }

    public int? Day { get; set; }

    public DayOfWeek? Weekday { get; set; }

    public int? Week { get; set; }

    public TaxHolidayObservance Observance { get; set; }

    public int? EveryYears { get; set; }

    public int? FirstYear { get; set; }

    public int? LastYear { get; set; }

    public string Source { get; set; }

    public string SourcePage { get; set; }

    [BindNever]
    public IList<SelectListItem> Months { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Weekdays { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Weeks { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Observances { get; set; } = [];
}
