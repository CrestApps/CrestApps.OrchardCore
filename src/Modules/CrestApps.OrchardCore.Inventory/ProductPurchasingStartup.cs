using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Drivers;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// The Purchasing card of a product's inventory settings: usual supplier, serial or lot tracking and the asset type of
/// delivered units, as far as the enabled features use them.
/// </summary>
[Feature(InventoryConstants.Features.Inventory)]
public sealed class ProductPurchasingStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddContentPart<InventoryPart>()
            .UseDisplayDriver<InventoryPartPurchasingDisplayDriver>();
}
