namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// What was found for a registry entry whose creation may have been interrupted.
/// </summary>
public enum ChildTenantLinkResult
{
    /// <summary>
    /// The entry names its tenant, because it did already or because the tenant was found and linked now.
    /// </summary>
    Linked,

    /// <summary>
    /// No tenant was written for the entry, so the creation has to start again.
    /// </summary>
    Missing,

    /// <summary>
    /// A tenant with the name of the entry exists and does not belong to it.
    /// </summary>
    Refused,
}
