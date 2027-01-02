namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// The schedule of an employer whose lookback taxes are at most an amount.
/// </summary>
public sealed class TaxDepositLookbackBand
{
    /// <summary>
    /// Gets or sets the most the taxes come to, or <see langword="null"/> for any amount above the band before.
    /// </summary>
    public decimal? UpTo { get; set; }

    /// <summary>
    /// Gets or sets the schedule (<see cref="DepositSchedules"/>).
    /// </summary>
    public string Schedule { get; set; }
}
