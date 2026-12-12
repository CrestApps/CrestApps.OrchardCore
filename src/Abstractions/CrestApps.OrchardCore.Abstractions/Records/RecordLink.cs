using CrestApps.Core.Models;

namespace CrestApps.OrchardCore.Records;

/// <summary>
/// A typed link between two records of any modules, such as a ticket and the asset it is about, or a change and the
/// configuration item it changes. A link is stored once, from the record it was made on (<see cref="From"/>) to the
/// other record (<see cref="To"/>), with a kind registered with
/// <see cref="RecordsServiceCollectionExtensions.AddRecordLinkKind"/>. Read from the other record, the link has the
/// kind's inverse, so "Problem" read from the problem is "Incident". There is at most one link per
/// <see cref="From"/>, <see cref="To"/> and <see cref="Kind"/>, in either direction.
/// </summary>
public sealed class RecordLink : CatalogItem
{
    /// <summary>
    /// Gets or sets the record the link was made on.
    /// </summary>
    public RecordRef From { get; set; }

    /// <summary>
    /// Gets or sets the record it links to.
    /// </summary>
    public RecordRef To { get; set; }

    /// <summary>
    /// Gets or sets how <see cref="From"/> relates to <see cref="To"/>, a kind registered with
    /// <see cref="RecordsServiceCollectionExtensions.AddRecordLinkKind"/>, such as <c>Related</c> or <c>Problem</c>.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the id of the user who made the link, or <see langword="null"/> when the site made it.
    /// </summary>
    public string CreatedById { get; set; }

    /// <summary>
    /// Gets or sets when the link was made (UTC).
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Returns whether the link joins the two records with a kind, read in either direction: <paramref name="from"/> to
    /// <paramref name="to"/> with <paramref name="kind"/>, or <paramref name="to"/> to <paramref name="from"/> with the
    /// inverse kind.
    /// </summary>
    /// <param name="from">The record the kind is read from.</param>
    /// <param name="to">The other record.</param>
    /// <param name="kind">The kind, read from <paramref name="from"/>.</param>
    /// <param name="inverseKind">The inverse of <paramref name="kind"/>.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    public bool Joins(RecordRef from, RecordRef to, string kind, string inverseKind)
        => (Same(From, from) && Same(To, to) && string.Equals(Kind, kind, StringComparison.OrdinalIgnoreCase))
            || (Same(From, to) && Same(To, from) && string.Equals(Kind, inverseKind, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Returns whether two references name the same record: kinds compare without case, ids exactly.
    /// </summary>
    /// <param name="first">The first reference.</param>
    /// <param name="second">The second reference.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    public static bool Same(RecordRef first, RecordRef second)
        => string.Equals(first.Kind, second.Kind, StringComparison.OrdinalIgnoreCase) && string.Equals(first.Id, second.Id, StringComparison.Ordinal);
}
