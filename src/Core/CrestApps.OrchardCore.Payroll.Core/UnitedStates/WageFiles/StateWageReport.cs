namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates.WageFiles;

/// <summary>
/// What a state's wage file of a quarter is written from.
/// </summary>
/// <param name="Year">The year.</param>
/// <param name="Quarter">The quarter, 1 to 4.</param>
/// <param name="CreatedOn">The day the file is made, in the site's time zone.</param>
/// <param name="Employers">The employers, each with its people.</param>
public sealed record StateWageReport(int Year, int Quarter, DateOnly CreatedOn, IReadOnlyList<StateWageEmployer> Employers)
{
    /// <summary>Gets the last month of the quarter.</summary>
    public int LastMonth => Quarter * 3;
}
