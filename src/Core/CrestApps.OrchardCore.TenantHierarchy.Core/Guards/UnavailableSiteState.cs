namespace CrestApps.OrchardCore.TenantHierarchy.Core.Guards;

/// <summary>
/// Why an address of a hierarchy answers with a page of the host.
/// </summary>
public enum UnavailableSiteState
{
    /// <summary>
    /// No tenant has the address, such as after a child tenant was removed.
    /// </summary>
    NotFound,

    /// <summary>
    /// The tenant of the address is suspended.
    /// </summary>
    Suspended,

    /// <summary>
    /// The tenant of the address is not set up yet.
    /// </summary>
    BeingCreated,

    /// <summary>
    /// The tenant of the address is offline for maintenance.
    /// </summary>
    Maintenance,
}
