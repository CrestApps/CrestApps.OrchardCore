namespace CrestApps.OrchardCore.SiteBackups.Models;

/// <summary>
/// The database of a site. It holds a connection string, so it is never shown, stored or logged.
/// </summary>
public sealed class SiteDatabase
{
    /// <summary>
    /// Gets or sets the kind, as one of <see cref="SiteBackupsConstants.DatabaseProviders"/> or the name of another
    /// Orchard Core provider.
    /// </summary>
    public string Provider { get; set; }

    /// <summary>
    /// Gets or sets how it is reached.
    /// </summary>
    public string ConnectionString { get; set; }

    /// <summary>
    /// Gets or sets the schema the site's tables are in, or <see langword="null"/> for the default one.
    /// </summary>
    public string Schema { get; set; }

    /// <summary>
    /// Gets or sets what the names of the site's tables begin with, or <see langword="null"/>.
    /// </summary>
    public string TablePrefix { get; set; }
}
