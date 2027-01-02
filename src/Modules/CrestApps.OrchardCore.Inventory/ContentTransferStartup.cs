using CrestApps.OrchardCore.ContentTransfer;
using CrestApps.OrchardCore.Inventory.ContentTransfer;
using CrestApps.OrchardCore.Inventory.Core.Models;
using CrestApps.OrchardCore.Inventory.Services;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Imports and exports how a product's stock is kept, and how many are available, with Content Transfer.
/// </summary>
[RequireFeatures(ContentTransferConstants.Feature.ModuleId)]
public sealed class ContentTransferStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<InventoryCountApplier>();
        services.AddContentPartImportHandler<InventoryPart, InventoryPartContentImportHandler>();
    }
}
