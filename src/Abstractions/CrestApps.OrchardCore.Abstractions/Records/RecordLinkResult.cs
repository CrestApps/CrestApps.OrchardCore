namespace CrestApps.OrchardCore.Records;

/// <summary>
/// The result of linking or unlinking two records.
/// </summary>
public sealed class RecordLinkResult
{
    /// <summary>
    /// Gets or sets the link made, found or removed.
    /// </summary>
    public RecordLink Link { get; set; }

    /// <summary>
    /// Gets or sets whether the call changed something: a new link was stored, or a link was removed.
    /// </summary>
    public bool Changed { get; set; }

    /// <summary>
    /// Gets or sets why the call was refused; empty when it succeeded.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets whether the call succeeded.
    /// </summary>
    public bool Succeeded => Errors.Count == 0;
}
