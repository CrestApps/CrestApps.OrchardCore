using CrestApps.Core.Models;
using CrestApps.OrchardCore.ContentTransfer.Ledger;

namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves.Comparisons;

/// <summary>
/// A difference somebody accepted. It holds for later comparisons too, as long as the values stay the same.
/// </summary>
public sealed class MoodleAcceptance : CatalogItem
{
    /// <summary>
    /// Gets or sets the Moodle site.
    /// </summary>
    public string SiteKey { get; set; }

    /// <summary>
    /// Gets or sets the kind of record.
    /// </summary>
    public string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the id of the record in Moodle.
    /// </summary>
    public string SourceId { get; set; }

    /// <summary>
    /// Gets or sets what was found, one of <see cref="MoodleComparisonReasons"/>.
    /// </summary>
    public string Code { get; set; }

    /// <summary>
    /// Gets or sets the values that were found.
    /// </summary>
    public string[] Values { get; set; } = [];

    /// <summary>
    /// Gets or sets why it is accepted, in the words of the person.
    /// </summary>
    public string Explanation { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who accepted it.
    /// </summary>
    public string UserId { get; set; }

    /// <summary>
    /// Gets or sets when it was accepted.
    /// </summary>
    public DateTime AcceptedUtc { get; set; }

    /// <summary>
    /// Gets the key a record is found by.
    /// </summary>
    /// <param name="siteKey">The Moodle site.</param>
    /// <param name="kind">The kind.</param>
    /// <param name="id">The id in Moodle.</param>
    /// <returns>The key.</returns>
    public static string GetRecordKey(string siteKey, string kind, string id)
        => MoodleHash.Of(siteKey, kind, id);

    /// <summary>
    /// Gets whether it accepts what was found.
    /// </summary>
    /// <param name="reason">What was found.</param>
    /// <returns><see langword="true"/> when nothing changed since.</returns>
    public bool Covers(ImportReason reason)
        => reason is not null && reason.Code == Code && (reason.Values ?? []).SequenceEqual(Values, StringComparer.Ordinal);
}
