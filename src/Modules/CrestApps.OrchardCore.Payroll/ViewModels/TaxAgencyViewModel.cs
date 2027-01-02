using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The fields of a tax agency.
/// </summary>
public class TaxAgencyViewModel
{
    public string Name { get; set; }

    public string Jurisdiction { get; set; }

    public string Code { get; set; }

    public string Group { get; set; }

    public string TaxCodes { get; set; }

    public bool EmployerLevy { get; set; }

    public bool NoDueDate { get; set; }

    public string Source { get; set; }

    public string SourcePage { get; set; }

    public string DefaultSchedule { get; set; }

    public string Holidays { get; set; }

    public bool MovesToWorkingDay { get; set; }

    public bool CutAtQuarterEnd { get; set; }

    public decimal? NextDayFrom { get; set; }

    public string ScheduleAfterNextDay { get; set; }

    public decimal? WithReturnBelow { get; set; }

    public bool YearlyReturn { get; set; }

    public decimal? CarriedUpTo { get; set; }

    public string LookbackPeriod { get; set; }

    public bool MonthlyAverage { get; set; }

    public IList<TaxAgencyBandViewModel> Bands { get; set; } = [];

    public IList<TaxAgencyScheduleViewModel> Schedules { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Groups { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> ScheduleNames { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Calendars { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> LookbackPeriods { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> Weekdays { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> DueWhen { get; set; } = [];

    [BindNever]
    public IList<SelectListItem> DueKinds { get; set; } = [];
}
