namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The fields of the days to report a new hire.
/// </summary>
public class NewHireReportingRuleViewModel
{
    public string Jurisdiction { get; set; }

    public int? Days { get; set; }

    public int? DaysAway { get; set; }

    public DateOnly? FirstDay { get; set; }

    public DateOnly? LastDay { get; set; }

    public string Source { get; set; }

    public string SourcePage { get; set; }
}
