namespace CrestApps.OrchardCore.Banking.AchOrigination.Models;

/// <summary>
/// A bank file that was made, or why it was not.
/// </summary>
public sealed class AchFileCreateResult
{
    /// <summary>
    /// Gets or sets the file, or <see langword="null"/> when it was refused.
    /// </summary>
    public AchOriginatedFile File { get; set; }

    /// <summary>
    /// Gets or sets the file's content, which holds full account numbers.
    /// </summary>
    public byte[] Content { get; set; }

    /// <summary>
    /// Gets or sets the trace number of each entry, by the id of the record it belongs to.
    /// </summary>
    public Dictionary<string, string> TraceNumbers { get; set; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets or sets a value indicating whether the file was made by an earlier request for the same record.
    /// </summary>
    public bool AlreadyExisted { get; set; }

    /// <summary>
    /// Gets or sets why the file was refused.
    /// </summary>
    public IReadOnlyList<string> Errors { get; set; } = [];

    /// <summary>
    /// Gets whether there is a file.
    /// </summary>
    public bool Succeeded
        => File is not null && Errors.Count == 0;
}
