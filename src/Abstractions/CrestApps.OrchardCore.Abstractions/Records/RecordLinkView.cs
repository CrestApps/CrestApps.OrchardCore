namespace CrestApps.OrchardCore.Records;

/// <summary>
/// A link as one record sees it.
/// </summary>
/// <param name="Link">The stored link.</param>
/// <param name="Record">The other record.</param>
/// <param name="Kind">The kind read from the record the list is about: the link's kind, or its inverse.</param>
public sealed record RecordLinkView(RecordLink Link, RecordRef Record, string Kind)
{
    /// <summary>
    /// Gets whether the link was made on the other record, so <see cref="Kind"/> is the inverse of the stored kind.
    /// </summary>
    public bool IsInverse => !RecordLink.Same(Link.To, Record);
}
