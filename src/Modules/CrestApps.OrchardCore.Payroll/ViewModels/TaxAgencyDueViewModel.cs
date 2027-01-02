namespace CrestApps.OrchardCore.Payroll.ViewModels;

/// <summary>
/// A due date of a deposit schedule, as it is edited.
/// </summary>
public class TaxAgencyDueViewModel
{
    /// <summary>
    /// The value of <see cref="When"/> for every period, or the next part of a month.
    /// </summary>
    public const string Period = "Period";

    /// <summary>
    /// The value of <see cref="When"/> for the deposit of a quarter's last month.
    /// </summary>
    public const string QuarterEnd = "QuarterEnd";

    /// <summary>
    /// The value of <see cref="When"/> for the deposit of December.
    /// </summary>
    public const string YearEnd = "YearEnd";

    public string When { get; set; } = Period;

    /// <summary>
    /// Gets or sets the kind, the name of a property of a due date: Day, LastDay, Days or WorkingDays. Empty for a row
    /// that isn't used.
    /// </summary>
    public string Kind { get; set; }

    public int? Number { get; set; }

    public int? Months { get; set; }
}
