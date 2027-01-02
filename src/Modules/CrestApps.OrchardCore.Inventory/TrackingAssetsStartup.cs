using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Inventory.Core;
using CrestApps.OrchardCore.Inventory.Core.Services;
using CrestApps.OrchardCore.Inventory.Tracking;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Inventory;

/// <summary>
/// Makes serialized units delivered to a customer into assets, linked to the requisition, order or work order they were
/// delivered for, when Assets is on.
/// </summary>
[Feature(InventoryConstants.Features.Tracking)]
[RequireFeatures(AssetsConstants.Features.Assets)]
public sealed class TrackingAssetsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddStockIssueObserver<AssetDeliveryObserver>();
        services.AddRecordLinks();
        services.AddRecordLinkKind(InventoryConstants.LinkKinds.ProcuredBy, InventoryConstants.LinkKinds.Procured, LocalizationSource.Create<TrackingAssetsStartup>("Procured by"), LocalizationSource.Create<TrackingAssetsStartup>("Procured"));
        services.AddRecordLinkKind(InventoryConstants.LinkKinds.DeliveredBy, InventoryConstants.LinkKinds.Delivered, LocalizationSource.Create<TrackingAssetsStartup>("Delivered by"), LocalizationSource.Create<TrackingAssetsStartup>("Delivered"));
    }
}
