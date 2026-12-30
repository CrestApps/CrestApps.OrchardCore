namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// How an agency tells an employer's deposit schedule from the taxes of an earlier period.
/// </summary>
public sealed class TaxDepositLookback
{
    /// <summary>
    /// Gets or sets the earlier period (<see cref="TaxLookbackPeriods"/>).
    /// </summary>
    public string Period { get; set; } = TaxLookbackPeriods.JulyToJune;

    /// <summary>
    /// Gets or sets a value indicating whether the bands are compared with the average of the period's months that had
    /// taxes instead of their total.
    /// </summary>
    public bool MonthlyAverage { get; set; }

    /// <summary>
    /// Gets or sets the schedules by the period's taxes, from the lowest amount.
    /// </summary>
    public IList<TaxDepositLookbackBand> Bands { get; set; } = [];
}
