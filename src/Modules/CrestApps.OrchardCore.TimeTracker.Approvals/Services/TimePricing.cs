using CrestApps.OrchardCore.Rates.Models;
using CrestApps.OrchardCore.TimeTracker.Core.Services;

namespace CrestApps.OrchardCore.TimeTracker.Approvals.Services;

/// <summary>
/// The priced time of a period, or why it can't be priced.
/// </summary>
internal sealed class TimePricing
{
    /// <summary>
    /// Gets the entries to post.
    /// </summary>
    public IReadOnlyList<TimePostingEntry> Entries { get; init; } = [];

    /// <summary>
    /// Gets the rate of each billed entry, by the entry's id.
    /// </summary>
    public IReadOnlyDictionary<string, RateSnapshot> Snapshots { get; init; } = new Dictionary<string, RateSnapshot>(StringComparer.Ordinal);

    /// <summary>
    /// Gets the entries whose rate was taken now, so they must be saved.
    /// </summary>
    public IReadOnlySet<string> Taken { get; init; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>
    /// Gets the code of the error that stopped the pricing.
    /// </summary>
    public string Code { get; init; }

    /// <summary>
    /// Gets why an entry can't be priced, or <see langword="null"/> when each one is.
    /// </summary>
    public string Error { get; init; }
}
