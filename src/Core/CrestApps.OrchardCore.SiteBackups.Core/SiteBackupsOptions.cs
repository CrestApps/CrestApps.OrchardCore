namespace CrestApps.OrchardCore.SiteBackups.Core;

/// <summary>
/// What the host's configuration says about backups. None of it can be changed from a page, because whoever can choose the
/// folder or the key can read or lose every site.
/// </summary>
public sealed class SiteBackupsOptions
{
    /// <summary>
    /// Gets or sets the key new backups are encrypted with: 32 random bytes as base64. Without it, no backup can be taken,
    /// and without a copy of it outside the server, none can be read when the server is lost.
    /// </summary>
    public string EncryptionKey { get; set; }

    /// <summary>
    /// Gets or sets keys that were used before, which older backups are still read with.
    /// </summary>
    public string[] PreviousEncryptionKeys { get; set; } = [];

    /// <summary>
    /// Gets or sets the full path of the folder backups are kept in. It should be a mounted volume of another server.
    /// </summary>
    public string Folder { get; set; }

    /// <summary>
    /// Gets or sets the full path of the folder a site is copied to before it is encrypted, or <see langword="null"/> for
    /// one in the application's data folder. What is in it is not encrypted.
    /// </summary>
    public string WorkFolder { get; set; }

    /// <summary>
    /// Gets or sets folders with the client tools of PostgreSQL, such as <c>/opt/pgsql-17/bin</c>. The usual places are
    /// looked at as well.
    /// </summary>
    public string[] PostgreSqlToolsFolders { get; set; } = [];

    /// <summary>
    /// Gets or sets where the log of each PostgreSQL server is kept, for restoring a site to a moment between two backups.
    /// </summary>
    public PostgreSqlArchiveOptions[] PostgreSqlArchives { get; set; } = [];

    /// <summary>
    /// Gets or sets how long one backup or one restore may take.
    /// </summary>
    public TimeSpan TimeLimit { get; set; } = TimeSpan.FromHours(6);

    /// <summary>
    /// Gets or sets how long a server keeps a backup it stopped working on before another server starts it again.
    /// </summary>
    public TimeSpan Lease { get; set; } = TimeSpan.FromMinutes(10);
}
