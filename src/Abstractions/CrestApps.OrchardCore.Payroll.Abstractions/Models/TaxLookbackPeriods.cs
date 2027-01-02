namespace CrestApps.OrchardCore.Payroll.Models;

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
