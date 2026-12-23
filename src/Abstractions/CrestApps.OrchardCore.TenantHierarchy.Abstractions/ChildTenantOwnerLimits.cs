namespace CrestApps.OrchardCore.TenantHierarchy;

/// <summary>
/// The longest values the registry of child tenants can look up. A longer owner is refused before it is saved, because a
/// database that enforces column lengths would fail the save.
/// </summary>
public static class ChildTenantOwnerLimits
{
    /// <summary>
    /// The longest kind of an owner record.
    /// </summary>
    public const int KindLength = 64;

    /// <summary>
    /// The longest id of an owner record.
    /// </summary>
    public const int IdLength = 128;

    /// <summary>
    /// The longest creation key.
    /// </summary>
    public const int CreationKeyLength = 128;
}
