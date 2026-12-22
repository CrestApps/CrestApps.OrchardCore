using CrestApps.OrchardCore.Agreements.Models;

namespace CrestApps.OrchardCore.Agreements.Core.Services;

/// <summary>
/// Rounds entries of time up, the pieces of a split entry (one <see cref="AgreementUsage.EntryId"/>) together: each piece
/// counts what it adds to the ones before it, so together they are the entry rounded once.
/// </summary>
internal sealed class PieceRounding
{
    private readonly Dictionary<string, decimal> _minutes = new(StringComparer.Ordinal);

    /// <summary>
    /// Counts an entry, or the next piece of one.
    /// </summary>
    /// <param name="usage">The entry.</param>
    /// <param name="roundingMinutes">What it is rounded up to.</param>
    /// <returns>The minutes.</returns>
    public decimal Count(AgreementUsage usage, int roundingMinutes)
    {
        if (string.IsNullOrEmpty(usage.EntryId))
        {
            return EntitlementCalculator.Round(usage.Amount, roundingMinutes);
        }

        var key = EntitlementCalculator.KeyOf(usage.Unit, usage.Source, usage.EntryId, usage.SourceRef, usage.StartUtc);
        var before = _minutes.GetValueOrDefault(key);
        _minutes[key] = before + usage.Amount;

        return EntitlementCalculator.Round(before + usage.Amount, roundingMinutes) - EntitlementCalculator.Round(before, roundingMinutes);
    }
}
