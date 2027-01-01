using CrestApps.OrchardCore.Learning.Moodle.Core;

namespace CrestApps.OrchardCore.Learning.Moodle.ContentTransfer;

/// <summary>
/// The limits of the Moodle import, bound from <c>CrestApps:Learning:MoodleImport</c>.
/// </summary>
public sealed class MoodleImportOptions
{
    /// <summary>
    /// Gets or sets the most entries a backup may hold.
    /// </summary>
    public int MaxEntries { get; set; } = new MoodleBackupLimits().MaxEntries;

    /// <summary>
    /// Gets or sets the most bytes a backup may expand to.
    /// </summary>
    public long MaxExpandedBytes { get; set; } = new MoodleBackupLimits().MaxExpandedBytes;

    /// <summary>
    /// Gets or sets the most characters an XML file of a backup may hold.
    /// </summary>
    public long MaxXmlCharacters { get; set; } = new MoodleBackupLimits().MaxXmlCharacters;

    internal MoodleBackupLimits ToLimits()
        => new()
        {
            MaxEntries = MaxEntries,
            MaxExpandedBytes = MaxExpandedBytes,
            MaxXmlCharacters = MaxXmlCharacters,
        };
}
