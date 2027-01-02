namespace CrestApps.OrchardCore.Inventory.Core.Models;

/// <summary>
/// How tracked units moved.
/// </summary>
public enum TrackedUnitMoveKind
{
    /// <summary>
    /// Moved from one location to another.
    /// </summary>
    Transferred = 0,

    /// <summary>
    /// Came back to stock after they were issued, such as returned by the customer.
    /// </summary>
    Returned = 1,
}
