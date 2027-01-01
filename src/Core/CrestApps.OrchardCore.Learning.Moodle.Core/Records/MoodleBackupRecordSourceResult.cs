namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// The outcome of opening course backups as one source.
/// </summary>
public sealed class MoodleBackupRecordSourceResult
{
    /// <summary>
    /// Gets the source, or <see langword="null"/> when it was refused.
    /// </summary>
    public MoodleBackupRecordSource Source { get; init; }

    /// <summary>
    /// Gets why the backups were refused, one of <see cref="MoodleBackupErrors"/>.
    /// </summary>
    public string Error { get; init; }

    /// <summary>
    /// Gets the backup or the value the refusal is about.
    /// </summary>
    public string ErrorDetail { get; init; }

    /// <summary>
    /// Gets the backups that are not used because a newer one of the same course is.
    /// </summary>
    public IReadOnlyList<MoodleSourceCourse> Older { get; init; } = [];
}
