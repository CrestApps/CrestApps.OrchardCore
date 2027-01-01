namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Why a backup was not added to a source, next to <see cref="MoodleBackupErrors"/>.
/// </summary>
public static class MoodleSourceErrors
{
    /// <summary>
    /// The same file is in the source already.
    /// </summary>
    public const string AlreadyAdded = nameof(AlreadyAdded);

    /// <summary>
    /// The backup was made with its people anonymized, so its records belong to nobody.
    /// </summary>
    public const string Anonymized = nameof(Anonymized);

    /// <summary>
    /// The source holds as many backups as it may.
    /// </summary>
    public const string TooManyFiles = nameof(TooManyFiles);

    /// <summary>
    /// A run reads the source, so it can't change now.
    /// </summary>
    public const string InUse = nameof(InUse);

    /// <summary>
    /// The source does not exist any more.
    /// </summary>
    public const string NotFound = nameof(NotFound);
}
