namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// The limits that apply when a Moodle course backup is read.
/// </summary>
public sealed class MoodleBackupLimits
{
    /// <summary>
    /// Gets or sets the most entries the archive may hold. A backup keeps every file of its SCORM packages, extracted, so
    /// it can hold many.
    /// </summary>
    public int MaxEntries { get; set; } = 100_000;

    /// <summary>
    /// Gets or sets the most bytes the archive may expand to.
    /// </summary>
    public long MaxExpandedBytes { get; set; } = 5L * 1024 * 1024 * 1024;

    /// <summary>
    /// Gets or sets the most characters an XML file of the backup may hold.
    /// </summary>
    public long MaxXmlCharacters { get; set; } = 100_000_000;
}
