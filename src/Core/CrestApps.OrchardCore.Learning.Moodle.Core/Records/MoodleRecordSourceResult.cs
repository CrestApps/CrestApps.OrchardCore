namespace CrestApps.OrchardCore.Learning.Moodle.Core.Records;

/// <summary>
/// The outcome of opening course backups, or the package of a whole site, as a source.
/// </summary>
public sealed class MoodleRecordSourceResult
{
    /// <summary>
    /// Gets the source, or <see langword="null"/> when it was refused.
    /// </summary>
    public IMoodleRecordSource Source { get; init; }

    /// <summary>
    /// Gets why it was refused, one of <see cref="MoodleBackupErrors"/> or of the errors of a package.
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
