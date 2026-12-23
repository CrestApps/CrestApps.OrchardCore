namespace CrestApps.OrchardCore.TenantHierarchy.Drivers;

/// <summary>
/// Names the record whose child tenants a card shows.
/// </summary>
public class OwnerChildTenantsCardViewModel
{
    /// <summary>
    /// Gets or sets the kind of the record.
    /// </summary>
    public string Kind { get; set; }

    /// <summary>
    /// Gets or sets the ID of the record in its kind.
    /// </summary>
    public string Id { get; set; }
}
