namespace CrestApps.OrchardCore.Payroll.Models;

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
