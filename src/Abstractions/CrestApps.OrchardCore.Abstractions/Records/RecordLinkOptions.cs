namespace CrestApps.OrchardCore.Records;

/// <summary>
/// The registered record link kinds, by kind. Kinds compare without case.
/// </summary>
public sealed class RecordLinkOptions
{
    /// <summary>
    /// Gets the kinds, by kind.
    /// </summary>
    public Dictionary<string, RecordLinkKind> Kinds { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets a kind, or <see langword="null"/> when nothing registers it.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The kind.</returns>
    public RecordLinkKind Find(string kind)
        => string.IsNullOrWhiteSpace(kind) ? null : Kinds.GetValueOrDefault(kind.Trim());

    /// <summary>
    /// Gets the inverse of a kind: the registered inverse, or the kind itself when nothing registers it.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The inverse kind.</returns>
    public string InverseOf(string kind)
        => Find(kind)?.InverseKind ?? kind;
}
