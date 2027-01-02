namespace CrestApps.OrchardCore.SiteBackups.Core;

/// <summary>
/// Where the base backups and the log of one PostgreSQL server are, so its sites can be restored to any moment.
/// </summary>
public sealed class PostgreSqlArchiveOptions
{
    /// <summary>
    /// Gets or sets the server as the connection strings of its sites name it, with the port when it isn't 5432, such as
    /// <c>db1.internal:5433</c>.
    /// </summary>
    public string Server { get; set; }

    /// <summary>
    /// Gets or sets the full path of the folder with the base backups: one folder for each, as <c>pg_basebackup</c> writes
    /// it in the plain format.
    /// </summary>
    public string BaseBackupsFolder { get; set; }

    /// <summary>
    /// Gets or sets the full path of the folder the <c>archive_command</c> of the server copies its log to.
    /// </summary>
    public string LogFolder { get; set; }

    /// <summary>
    /// Gets or sets the <c>restore_command</c> that gets a file of the log, when a tool keeps it in its own format.
    /// <see langword="null"/> copies it from <see cref="LogFolder"/>.
    /// </summary>
    public string RestoreCommand { get; set; }
}
