namespace CrestApps.OrchardCore.TenantHierarchy.Models;

/// <summary>
/// Where a second database and folder of a child tenant stand.
/// </summary>
public enum ChildTenantReplacementState
{
    /// <summary>
    /// They are being filled and not in use yet.
    /// </summary>
    Prepared,

    /// <summary>
    /// The child tenant is being moved to them.
    /// </summary>
    Switching,

    /// <summary>
    /// The child tenant used them before, and they are kept until a person removes them.
    /// </summary>
    Kept,
}
