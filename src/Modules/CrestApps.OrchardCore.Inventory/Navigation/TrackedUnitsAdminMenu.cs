using CrestApps.OrchardCore.Inventory.Controllers;
using CrestApps.OrchardCore.Inventory.Core;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Mvc.Core.Utilities;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Inventory.Navigation;

/// <summary>
/// Commerce › Serial Numbers, beside Inventory.
/// </summary>
public sealed class TrackedUnitsAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _routeValues = new()
    {
        { "area", InventoryConstants.Features.Inventory },
        { "controller", typeof(TrackedUnitsAdminController).ControllerName() },
        { "action", nameof(TrackedUnitsAdminController.Index) },
    };

    internal readonly IStringLocalizer S;

    public TrackedUnitsAdminMenu(IStringLocalizer<TrackedUnitsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Commerce"], commerce => commerce
                .Add(S["Serial numbers"], S["Serial numbers"].PrefixPosition("0.302"), units => units
                    .Id("trackedUnits")
                    .Action(_routeValues)
                    .Permission(InventoryPermissions.ViewInventory)
                    .LocalNav()
                )
            );

        return ValueTask.CompletedTask;
    }
}
