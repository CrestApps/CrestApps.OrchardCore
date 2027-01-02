using CrestApps.Core;
using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.Payroll.Core.Canada;

/// <summary>
/// The parts of the CRA's and Revenu Québec's remittance rules an employer enters from their guides.
/// </summary>
public sealed class CanadaRemittanceRules
{
    /// <summary>
    /// Gets or sets a value indicating whether a remittance due on a Saturday, a Sunday or a public holiday is due the
    /// next working day. Off, the date stays, which is never late.
    /// </summary>
    public bool MovesToWorkingDay { get; set; }

    /// <summary>
    /// Gets or sets the public holidays the agencies recognize.
    /// </summary>
    public IList<DateOnly> PublicHolidays { get; set; } = [];

    /// <summary>
    /// Gets or sets the average monthly amount up to which an employer can be a quarterly remitter, or
    /// <see langword="null"/>.
    /// </summary>
    public decimal? QuarterlyUpTo { get; set; }

    /// <summary>
    /// Gets or sets the average monthly amount up to which an employer is a regular, monthly remitter.
    /// </summary>
    public decimal? MonthlyUpTo { get; set; }

    /// <summary>
    /// Gets or sets the average monthly amount up to which an employer remits twice a month; four times a month above it.
    /// </summary>
    public decimal? TwiceMonthlyUpTo { get; set; }
}
