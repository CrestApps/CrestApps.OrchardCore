namespace CrestApps.OrchardCore.Learning.Moodle.Core.Moves;

/// <summary>
/// Why a change to a source was refused, besides what <see cref="Records.MoodleBackupErrors"/> and
/// <see cref="SitePackages.SitePackageErrors"/> say of the files.
/// </summary>
public static class MoodleSourceErrors
{
    /// <summary>
    /// The backup or package is there already.
    /// </summary>
    public const string AlreadyAdded = nameof(AlreadyAdded);

    /// <summary>
    /// The backup was made without the names of its people.
    /// </summary>
    public const string Anonymized = nameof(Anonymized);

    /// <summary>
    /// The source has as many files as it may have.
    /// </summary>
    public const string TooManyFiles = nameof(TooManyFiles);

    /// <summary>
    /// A run is reading the source.
    /// </summary>
    public const string InUse = nameof(InUse);

    /// <summary>
    /// The source, or its file or package, does not exist.
    /// </summary>
    public const string NotFound = nameof(NotFound);

    /// <summary>
    /// A package can't be added to course backups.
    /// </summary>
    public const string HasBackups = nameof(HasBackups);

    /// <summary>
    /// A course backup can't be added to packages.
    /// </summary>
    public const string HasPackages = nameof(HasPackages);

    /// <summary>
    /// A later package has files only this one has.
    /// </summary>
    public const string PackageNeeded = nameof(PackageNeeded);

    /// <summary>
    /// The package is being read and is ready in a while.
    /// </summary>
    public const string Preparing = nameof(Preparing);

    /// <summary>
    /// The server has no room for the content of the package.
    /// </summary>
    public const string NoRoom = nameof(NoRoom);

    /// <summary>
    /// Something unexpected happened while the package was extracted, which the log has.
    /// </summary>
    public const string PreparationFailed = nameof(PreparationFailed);
}
