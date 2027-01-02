namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// How a deposit schedule of a tax agency works, as it is edited.
/// </summary>
public class TaxAgencyScheduleViewModel
{
    public string Schedule { get; set; }

    /// <summary>
    /// Gets or sets the last days of a month's parts but the last one, with commas.
    /// </summary>
    public string PartEnds { get; set; }

    public DayOfWeek WeekEndsOn { get; set; } = DayOfWeek.Friday;

    public decimal? Above { get; set; }

    public decimal? AfterPayrollFrom { get; set; }

    public IList<TaxAgencyDueViewModel> Due { get; set; } = [];
}
