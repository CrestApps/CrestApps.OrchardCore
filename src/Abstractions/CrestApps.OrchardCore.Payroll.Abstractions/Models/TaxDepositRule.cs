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

/// <summary>
/// When a deposit is due, counted from the end of its period. The first of <see cref="WorkingDays"/>, <see cref="Days"/>,
/// <see cref="Day"/> and <see cref="LastDay"/> that is set decides.
/// </summary>
public sealed class TaxDepositDue
{
    /// <summary>
    /// Gets or sets how many months after the period's month <see cref="Day"/> and <see cref="LastDay"/> are in: 1 for the
    /// next month, 0 for the same one.
    /// </summary>
    public int Months { get; set; } = 1;

    /// <summary>
    /// Gets or sets the day of the month.
    /// </summary>
    public int? Day { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether it is the month's last day.
    /// </summary>
    public bool LastDay { get; set; }

    /// <summary>
    /// Gets or sets how many days after the period.
    /// </summary>
    public int? Days { get; set; }

    /// <summary>
    /// Gets or sets how many working days after the period.
    /// </summary>
    public int? WorkingDays { get; set; }
}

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

/// <summary>
/// The earlier periods agencies look back to.
/// </summary>
public static class TaxLookbackPeriods
{
    /// <summary>
    /// July 1 of the second preceding year to June 30 of the preceding year.
    /// </summary>
    public const string JulyToJune = "JulyToJune";

    /// <summary>
    /// The second preceding calendar year.
    /// </summary>
    public const string SecondPrecedingYear = "SecondPrecedingYear";
}
