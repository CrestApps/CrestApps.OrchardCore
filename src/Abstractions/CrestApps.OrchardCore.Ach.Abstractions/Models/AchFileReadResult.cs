namespace CrestApps.OrchardCore.Ach.Models;

/// <summary>
/// A Nacha file read back into its records, with what is wrong with it.
/// </summary>
public sealed class AchFileReadResult
{
    /// <summary>
    /// Gets or sets the records read.
    /// </summary>
    public AchFile File { get; set; } = new();

    /// <summary>
    /// Gets or sets what is wrong with the file: records of the wrong length or type, records out of place, and
    /// controls that do not match the entries.
    /// </summary>
    public IList<string> Problems { get; set; } = [];
}
