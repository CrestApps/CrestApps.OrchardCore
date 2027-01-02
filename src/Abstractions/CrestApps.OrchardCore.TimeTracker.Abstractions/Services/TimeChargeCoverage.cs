using CrestApps.OrchardCore.Records;

namespace CrestApps.OrchardCore.TimeTracker.Services;

/// <summary>
/// How much of the time charged to a record (such as an agreement) the record covers, for posting: the kind of cover,
/// the rounding of each entry, the customer billed and the covered minutes of each entry.
/// </summary>
public sealed class TimeChargeCoverage
{
    /// <summary>
    /// Gets or sets the kind of cover.
    /// </summary>
    public TimeCoverageKind Kind { get; set; }

    /// <summary>
    /// Gets or sets the minutes each entry is rounded up to a multiple of before it counts: 0, 6, 15 or 30.
    /// </summary>
    public int RoundingMinutes { get; set; }

    /// <summary>
    /// Gets or sets the covered minutes of each entry, after rounding, by entry id, for <see cref="TimeCoverageKind.Hours"/>;
    /// an entry it doesn't name is covered for none of its minutes.
    /// </summary>
    public IReadOnlyDictionary<string, int> CoveredMinutes { get; set; } = new Dictionary<string, int>(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets the customer the uncovered minutes are billed to, such as the agreement's account.
    /// </summary>
    public RecordRef Party { get; set; }

    /// <summary>
    /// Gets or sets the customer's name, or <see langword="null"/> when the record doesn't know it: it is looked up then.
    /// </summary>
    public string PartyName { get; set; }
}
