namespace CrestApps.OrchardCore.Payroll.Models;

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
