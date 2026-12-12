using CrestApps.OrchardCore.Inventory.Controllers;
using CrestApps.OrchardCore.Inventory.Core;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Localization;
using OrchardCore.Mvc.Core.Utilities;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.Inventory.Navigation;

/// <summary>
/// Commerce › Requisitions, beside Purchase Orders.
/// </summary>
public sealed class PurchaseRequisitionsAdminMenu : AdminNavigationProvider
{
    private static readonly RouteValueDictionary _routeValues = new()
    {
        { "area", InventoryConstants.Features.Inventory },
        { "controller", typeof(PurchaseRequisitionsAdminController).ControllerName() },
        { "action", nameof(PurchaseRequisitionsAdminController.Index) },
    };

    internal readonly IStringLocalizer S;

    public PurchaseRequisitionsAdminMenu(IStringLocalizer<PurchaseRequisitionsAdminMenu> stringLocalizer)
    {
        S = stringLocalizer;
    }

    protected override ValueTask BuildAsync(NavigationBuilder builder)
    {
        builder
            .Add(S["Commerce"], commerce => commerce
                .Add(S["Requisitions"], S["Requisitions"].PrefixPosition("0.305"), requisitions => requisitions
                    .Id("purchaseRequisitions")
                    .Action(_routeValues)
                    .Permission(ProcurementPermissions.RequestPurchases)
                    .LocalNav()
                )
            );

        return ValueTask.CompletedTask;
    }
}
