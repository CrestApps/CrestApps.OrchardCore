namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// The fields of the occupations whose tips qualify.
/// </summary>
public class TippedOccupationViewModel
{
    public string Code { get; set; }

    public string Title { get; set; }

    public string Source { get; set; }

    public string SourcePage { get; set; }
}
