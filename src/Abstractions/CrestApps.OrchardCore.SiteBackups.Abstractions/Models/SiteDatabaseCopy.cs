namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// A copy of a database as it was at one moment, in a file.
/// </summary>
public sealed class SiteDatabaseCopy
{
    /// <summary>
    /// Gets or sets the file.
    /// </summary>
    public string FilePath { get; set; }

    /// <summary>
    /// Gets or sets what the file is, for the provider that reads it back.
    /// </summary>
    public string Format { get; set; }

    /// <summary>
    /// Gets or sets whether the file is compressed already.
    /// </summary>
    public bool IsCompressed { get; set; }

    /// <summary>
    /// Gets or sets the version of the database server or library.
    /// </summary>
    public string ServerVersion { get; set; }

    /// <summary>
    /// Gets or sets the UTC moment the copy shows.
    /// </summary>
    public DateTime TakenUtc { get; set; }

    /// <summary>
    /// Gets the rows of each table at that moment, which a restored copy is compared with.
    /// </summary>
    public Dictionary<string, long> Rows { get; init; } = new(StringComparer.Ordinal);

    /// <summary>
    /// Gets the files of the site's folder that are the database itself, so they are not copied as files.
    /// </summary>
    public List<string> DatabaseFiles { get; init; } = [];
}
