namespace CrestApps.OrchardCore.SiteBackups;

/// <summary>
/// A backup that can't be taken, kept or read, for a reason a person can act on.
/// </summary>
public sealed class SiteBackupException : Exception
{
    /// <summary>
    /// Initializes a new instance of the <see cref="SiteBackupException"/> class.
    /// </summary>
    /// <param name="error">One of <see cref="SiteBackupErrors"/>.</param>
    /// <param name="detail">What the log should say. Never a password or a connection string.</param>
    /// <param name="innerException">What caused it.</param>
    public SiteBackupException(string error, string detail = null, Exception innerException = null)
        : base(string.IsNullOrEmpty(detail) ? error : $"{error}: {detail}", innerException)
    {
        ArgumentException.ThrowIfNullOrEmpty(error);

        Error = error;
        Detail = detail;
    }

    /// <summary>
    /// Gets why, as one of <see cref="SiteBackupErrors"/>.
    /// </summary>
    public string Error { get; }

    /// <summary>
    /// Gets what the log says about it.
    /// </summary>
    public string Detail { get; }

    /// <summary>
    /// Gets whether trying again can't help before a person changed something.
    /// </summary>
    public bool NeedsPerson => Error is SiteBackupErrors.NoKey or
        SiteBackupErrors.InvalidKey or
        SiteBackupErrors.NoFolder or
        SiteBackupErrors.FolderEmpty or
        SiteBackupErrors.SiteNotFound or
        SiteBackupErrors.DatabaseNotSupported or
        SiteBackupErrors.SharedTables or
        SiteBackupErrors.NoDatabaseTools or
        SiteBackupErrors.RunsAsRoot;
}
