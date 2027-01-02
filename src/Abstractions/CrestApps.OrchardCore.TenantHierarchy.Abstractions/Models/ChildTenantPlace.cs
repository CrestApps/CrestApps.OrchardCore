namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// An empty database and folder a child tenant can be moved to. Its connection string is a secret: don't log or store it.
/// </summary>
public sealed class ChildTenantPlace
{
    /// <summary>
    /// Gets the identifier of the replacement.
    /// </summary>
    public string Id { get; init; }

    /// <summary>
    /// Gets the folder, which exists and is empty.
    /// </summary>
    public string Folder { get; init; }

    /// <summary>
    /// Gets the kind of database, as Orchard Core names it.
    /// </summary>
    public string DatabaseProvider { get; init; }

    /// <summary>
    /// Gets the connection string.
    /// </summary>
    public string ConnectionString { get; init; }

    /// <summary>
    /// Gets the schema the tables have to be in, or <see langword="null"/>. It isn't there yet.
    /// </summary>
    public string Schema { get; init; }
}
