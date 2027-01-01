namespace CrestApps.OrchardCore.Learning.Moodle.Core;

/// <summary>
/// The result of reading a Moodle course backup.
/// </summary>
public sealed class MoodleBackupReadResult
{
    /// <summary>
    /// Gets or sets why the backup was refused, one of <see cref="MoodleBackupErrors"/>, or <see langword="null"/>.
    /// </summary>
    public string Error { get; set; }

    /// <summary>
    /// Gets or sets what the refusal is about, such as the file or the rule.
    /// </summary>
    public string ErrorDetail { get; set; }

    /// <summary>
    /// Gets or sets the backup read.
    /// </summary>
    public MoodleBackup Backup { get; set; }

    /// <summary>
    /// Gets a value indicating whether the backup was read.
    /// </summary>
    public bool Succeeded => Error is null;
}
