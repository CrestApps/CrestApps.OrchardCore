namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// A schedule of a tax agency's lookback, as it is edited.
/// </summary>
public class TaxAgencyBandViewModel
{
    public decimal? UpTo { get; set; }

    public string Schedule { get; set; }
}
