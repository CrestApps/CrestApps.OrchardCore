using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.TaxBandits.Models;

/// <summary>
/// A state's copies of the year's Forms W-2, filed on their own because the state has no yearly form that goes with them.
/// </summary>
/// <param name="Filing">The filing with the Forms W-2.</param>
/// <param name="State">The state's two letters.</param>
public sealed record TaxBanditsStateCopies(PayrollFiling Filing, string State)
{
    private const string TargetTypePrefix = "TaxBanditsStateCopies-";

    /// <summary>
    /// Gets what e-filing calls a state's copies. Each state has a name of its own, because all of them belong to one filing.
    /// </summary>
    /// <param name="state">The state's two letters.</param>
    /// <returns>The kind of document.</returns>
    public static string TargetTypeOf(string state)
        => TargetTypePrefix + state;

    /// <summary>
    /// Gets the state a kind of document is for.
    /// </summary>
    /// <param name="targetType">The kind of document.</param>
    /// <returns>The state's two letters, or <see langword="null"/> when it is another kind.</returns>
    public static string StateOf(string targetType)
        => targetType?.StartsWith(TargetTypePrefix, StringComparison.Ordinal) == true ? targetType[TargetTypePrefix.Length..] : null;
}
