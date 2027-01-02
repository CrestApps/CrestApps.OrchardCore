using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Inventory.Core.Services;

/// <summary>
/// Who may search the serial numbers in stock besides someone who views inventory: a module that picks serial numbers
/// on its own pages, such as Shipping for a shipment or Work Orders for parts used, adds the permission of those pages.
/// </summary>
public sealed class SerialNumberSearchOptions
{
    /// <summary>
    /// Gets the permissions that let someone search the serial numbers in stock.
    /// </summary>
    public List<Permission> Permissions { get; } = [];
}
