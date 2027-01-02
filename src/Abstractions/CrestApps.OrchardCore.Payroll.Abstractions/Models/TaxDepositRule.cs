namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// How one deposit schedule of an agency works, where it differs from the schedule's general meaning.
/// </summary>
public sealed class TaxDepositRule
{
    /// <summary>
    /// Gets or sets the last days of a month's parts but the last one, such as 15 for twice a month; empty for the
    /// schedule's own periods.
    /// </summary>
    public IList<int> PartEnds { get; set; } = [];

    /// <summary>
    /// Gets or sets the last day of a week, for a weekly schedule.
    /// </summary>
    public DayOfWeek WeekEndsOn { get; set; } = DayOfWeek.Friday;

    /// <summary>
    /// Gets or sets when a deposit is due: one for every period, or one for each part of a month.
    /// </summary>
    public IList<TaxDepositDue> Due { get; set; } = [];

    /// <summary>
    /// Gets or sets when the deposit of a quarter's last month is due, or <see langword="null"/> when like the others.
    /// </summary>
    public TaxDepositDue QuarterEndDue { get; set; }

    /// <summary>
    /// Gets or sets when the deposit of December is due, or <see langword="null"/> when like the others.
    /// </summary>
    public TaxDepositDue YearEndDue { get; set; }

    /// <summary>
    /// Gets or sets the amount a period's taxes must be more than for a deposit of their own; otherwise they are paid with
    /// the quarter. <see langword="null"/> for any amount.
    /// </summary>
    public decimal? Above { get; set; }

    /// <summary>
    /// Gets or sets the taxes added up since the last deposit from which they are due after the pay date, for a schedule
    /// that follows each payroll, or <see langword="null"/>.
    /// </summary>
    public decimal? AfterPayrollFrom { get; set; }
}
