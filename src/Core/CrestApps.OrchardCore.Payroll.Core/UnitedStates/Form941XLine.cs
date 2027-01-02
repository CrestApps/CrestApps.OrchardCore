namespace CrestApps.OrchardCore.Payroll.Core.UnitedStates;

/// <summary>
/// A line of Form 941-X with a correction.
/// </summary>
/// <param name="Line">The line of Form 941-X.</param>
/// <param name="Of">The line of Form 941 it corrects.</param>
/// <param name="Now">The correct amount (column 1).</param>
/// <param name="Before">The amount reported before (column 2).</param>
/// <param name="Tax">The correction of the tax (column 4), or <see langword="null"/> for the line that has none.</param>
public sealed record Form941XLine(string Line, string Of, decimal Now, decimal Before, decimal? Tax)
{
    /// <summary>
    /// Gets the difference (column 3).
    /// </summary>
    public decimal Difference
        => Now - Before;
}
