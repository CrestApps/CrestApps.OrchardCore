namespace CrestApps.OrchardCore.Payroll.Models;

/// <summary>
/// An agency payroll taxes are paid to: which taxes it takes, and how its deposits fall due. What an agency doesn't say
/// follows the general meaning of a deposit schedule (<see cref="DepositSchedules"/>).
/// </summary>
public sealed class TaxAgency
{
    /// <summary>
    /// Gets or sets the agency's stored code, such as US-CO-FAMLI, when its taxes are a liability of their own;
    /// <see langword="null"/> for the agency that takes a jurisdiction's other taxes.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the agency's name.
    /// </summary>
    public string Name { get; set; }

    /// <summary>
    /// Gets or sets the jurisdiction, such as US or US-CO.
    /// </summary>
    public string Jurisdiction { get; set; }

    /// <summary>
    /// Gets or sets the group of taxes (<see cref="TaxLiabilityGroups"/>).
    /// </summary>
    public string Group { get; set; } = TaxLiabilityGroups.Withholding;

    /// <summary>
    /// Gets or sets the tax codes the agency takes whatever their category; empty for the taxes of the group.
    /// </summary>
    public IList<string> TaxCodes { get; set; } = [];

    /// <summary>
    /// Gets or sets the deposit schedule of an employer whose registration has none.
    /// </summary>
    public string DefaultSchedule { get; set; }

    /// <summary>
    /// Gets or sets how the agency's schedules differ from their general meaning, by schedule
    /// (<see cref="DepositSchedules"/>).
    /// </summary>
    public IDictionary<string, TaxDepositRule> Schedules { get; set; } = new Dictionary<string, TaxDepositRule>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets which days don't count as working days (<see cref="TaxHolidays"/>).
    /// </summary>
    public string Holidays { get; set; } = TaxHolidays.Weekends;

    /// <summary>
    /// Gets or sets days that don't count as working days besides those of <see cref="Holidays"/>, such as the public
    /// holidays an employer entered.
    /// </summary>
    public IList<DateOnly> PublicHolidays { get; set; } = [];

    /// <summary>
    /// Gets or sets a value indicating whether a deposit due on a day that isn't a working day is due the next one. When
    /// the agency isn't known to allow it, the date stays, which is never late.
    /// </summary>
    public bool MovesToWorkingDay { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether a deposit period with pay dates of two quarters is two deposits.
    /// </summary>
    public bool CutAtQuarterEnd { get; set; }

    /// <summary>
    /// Gets or sets the taxes added up in a deposit period from which they are due the next working day, or
    /// <see langword="null"/> for no such rule.
    /// </summary>
    public decimal? NextDayFrom { get; set; }

    /// <summary>
    /// Gets or sets the schedule a monthly depositor follows after a next-day deposit, for the rest of the year and the
    /// next one, or <see langword="null"/>.
    /// </summary>
    public string ScheduleAfterNextDay { get; set; }

    /// <summary>
    /// Gets or sets the taxes of a return period below which they may be paid with the return, or
    /// <see langword="null"/>.
    /// </summary>
    public decimal? WithReturnBelow { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the return is for a year instead of a quarter.
    /// </summary>
    public bool YearlyReturn { get; set; }

    /// <summary>
    /// Gets or sets the amount up to which a quarter's taxes are carried to the next one, or <see langword="null"/>.
    /// </summary>
    public decimal? CarriedUpTo { get; set; }

    /// <summary>
    /// Gets or sets how an earlier period's taxes decide the schedule, or <see langword="null"/> when the agency assigns
    /// it.
    /// </summary>
    public TaxDepositLookback Lookback { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether there is no due date to give: the payee bills the taxes, such as an insurer
    /// its premium, or its dates are not known here.
    /// </summary>
    public bool NoDueDate { get; set; }

    /// <summary>
    /// Gets or sets the id of the official document the rules come from, in the source register.
    /// </summary>
    public string Source { get; set; }

    /// <summary>
    /// Gets or sets where in the document they are, such as p. 6.
    /// </summary>
    public string SourcePage { get; set; }
}

/// <summary>
/// The days that don't count as working days for deposits, besides Saturdays and Sundays.
/// </summary>
public static class TaxHolidays
{
    /// <summary>
    /// None: only Saturdays and Sundays are left out. The date is never later than the agency's.
    /// </summary>
    public const string Weekends = "Weekends";

    /// <summary>
    /// The holidays of the Federal Reserve Banks, for an agency that counts banking days.
    /// </summary>
    public const string Banking = "Banking";

    /// <summary>
    /// The legal holidays of the District of Columbia, for the Internal Revenue Service.
    /// </summary>
    public const string FederalTax = "FederalTax";
}
