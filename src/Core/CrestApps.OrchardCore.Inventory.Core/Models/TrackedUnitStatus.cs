namespace CrestApps.OrchardCore.Inventory.Core.Models;

/// <summary>
/// Where tracked units stand.
/// </summary>
public enum TrackedUnitStatus
{
    /// <summary>
    /// In stock, at its location.
    /// </summary>
    InStock = 0,

    /// <summary>
    /// Issued: every unit left stock.
    /// </summary>
    Issued = 1,
}
