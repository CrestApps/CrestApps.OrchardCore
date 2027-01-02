namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// The database in a backup.
/// </summary>
public sealed class SiteBackupDatabase
{
    /// <summary>
    /// Gets or sets the kind of database. It can be restored only to the same kind.
    /// </summary>
    public string Provider { get; set; }

    /// <summary>
    /// Gets or sets what the file is, for the provider that reads it back.
    /// </summary>
    public string Format { get; set; }

    /// <summary>
    /// Gets or sets the version of the database server or library it was copied from.
    /// </summary>
    public string ServerVersion { get; set; }

    /// <summary>
    /// Gets or sets the schema the tables are in, or <see langword="null"/>.
    /// </summary>
    public string Schema { get; set; }

    /// <summary>
    /// Gets or sets what the names of the tables begin with, or <see langword="null"/>.
    /// </summary>
    public string TablePrefix { get; set; }

    /// <summary>
    /// Gets or sets the file.
    /// </summary>
    public SiteBackupFile File { get; set; }

    /// <summary>
    /// Gets the rows of each table.
    /// </summary>
    public Dictionary<string, long> Rows { get; init; } = new(StringComparer.Ordinal);
}
