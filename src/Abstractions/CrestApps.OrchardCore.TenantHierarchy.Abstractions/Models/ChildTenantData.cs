namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// Where the data of a child tenant is, for the parent's own work on it, such as a backup. It holds the connection string
/// of the child tenant, so it is never shown, stored or logged.
/// </summary>
public sealed class ChildTenantData
{
    /// <summary>
    /// Gets or sets the tenant name.
    /// </summary>
    public string TenantName { get; set; }

    /// <summary>
    /// Gets or sets the folder of the files of the child tenant.
    /// </summary>
    public string Folder { get; set; }

    /// <summary>
    /// Gets or sets the kind of its database, by the name Orchard Core gives its provider.
    /// </summary>
    public string DatabaseProvider { get; set; }

    /// <summary>
    /// Gets or sets how its database is reached. For SQLite it names the file.
    /// </summary>
    public string ConnectionString { get; set; }

    /// <summary>
    /// Gets or sets the schema its tables are in, or <see langword="null"/>.
    /// </summary>
    public string Schema { get; set; }

    /// <summary>
    /// Gets or sets what the names of its tables begin with, or <see langword="null"/>.
    /// </summary>
    public string TablePrefix { get; set; }

    /// <summary>
    /// Gets the settings that describe the child tenant. Settings a host's administrator added, which can be secrets of the
    /// host, are not among them.
    /// </summary>
    public Dictionary<string, string> Settings { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}
