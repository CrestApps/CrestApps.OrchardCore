using OrchardCore.Admin;
using OrchardCore.DisplayManagement;

namespace CrestApps.OrchardCore.Inventory.Tracking;

/// <summary>
/// Commerce › Serial Numbers.
/// </summary>
public class TrackedUnitIndexViewModel
{
    public TrackedUnitIndexOptions Options { get; set; }

    public AdminListContext List { get; set; }
}
