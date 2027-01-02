namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// A second database and folder of a child tenant: one it is restored to, or the ones it had before.
/// </summary>
public sealed class ChildTenantReplacement
{
    /// <summary>
    /// Gets or sets its identifier, which is also the name of its folder.
    /// </summary>
    public string Id { get; set; }

    /// <summary>
    /// Gets or sets where it stands.
    /// </summary>
    public ChildTenantReplacementState State { get; set; }

    /// <summary>
    /// Gets or sets the UTC time it was made, or the time the child tenant stopped using it.
    /// </summary>
    public DateTime CreatedUtc { get; set; }

    /// <summary>
    /// Gets or sets the strategy its database was made with.
    /// </summary>
    public ChildDatabaseStrategy DatabaseStrategy { get; set; }

    /// <summary>
    /// Gets or sets the pool its database was made in.
    /// </summary>
    public string DatabasePool { get; set; }

    /// <summary>
    /// Gets or sets the name of what was made in the pool.
    /// </summary>
    public string ProvisionedResource { get; set; }

    /// <summary>
    /// Gets or sets its connection string, protected with the keys of the parent tenant.
    /// </summary>
    public string ProtectedConnectionString { get; set; }

    /// <summary>
    /// Gets or sets the UTC moment its data was restored to, when nobody let the child tenant work by itself since.
    /// </summary>
    public DateTime? RestorePointUtc { get; set; }

    /// <summary>
    /// Gets or sets whether the child tenant answered requests before the switch, so it does again after it.
    /// </summary>
    public bool? WasRunning { get; set; }

    /// <summary>
    /// Gets or sets the replacement that holds what the child tenant had before the switch, while it is switching.
    /// </summary>
    public string PreviousId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the place the child tenant moved to from this one.
    /// </summary>
    public string ReplacedById { get; set; }
}
