using CrestApps.OrchardCore.Payroll.Models;

namespace CrestApps.OrchardCore.TaxBandits.Models;

/// <summary>
/// A state's copies of the year's Forms W-2 or 1099-NEC, filed on their own because the state has no yearly form that goes
/// with them.
/// </summary>
/// <param name="Filing">The filing with the forms.</param>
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
    /// Gets a person's amounts of a state as a whole, without those of its places.
    /// </summary>
    /// <param name="person">The person's form, or <see langword="null"/>.</param>
    /// <param name="state">The state's two letters.</param>
    /// <returns>The amounts.</returns>
    public static IEnumerable<PayrollFilingJurisdictionAmount> AmountsOf(PayrollFilingPerson person, string state)
        => (person?.JurisdictionAmounts ?? []).Where(amount => !amount.IsLocal && string.Equals(amount.Region, $"US-{state}", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Gets the state a kind of document is for.
    /// </summary>
    /// <param name="targetType">The kind of document.</param>
    /// <returns>The state's two letters, or <see langword="null"/> when it is another kind.</returns>
    public static string StateOf(string targetType)
        => targetType?.StartsWith(TargetTypePrefix, StringComparison.Ordinal) == true ? targetType[TargetTypePrefix.Length..] : null;
}
