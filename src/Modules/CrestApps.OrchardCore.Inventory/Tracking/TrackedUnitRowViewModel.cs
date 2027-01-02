using CrestApps.OrchardCore.Inventory.Core.Models;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// A serial number or lot as a row of the list.
/// </summary>
public class TrackedUnitRowViewModel
{
    public TrackedUnit Unit { get; set; }

    public string LocationName { get; set; }
}
