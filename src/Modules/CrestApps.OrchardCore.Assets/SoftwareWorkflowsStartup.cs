using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.FollowUps;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Software;
using OrchardCore.Workflows.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Starts workflows when a software license is created, changed, deleted or about to expire, and when a warranty is
/// about to end, and installs a license on an asset from a task.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class SoftwareWorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<SoftwareLicenseCreatedEvent, AssetEventDisplayDriver<SoftwareLicenseCreatedEvent>>();
        services.AddActivity<SoftwareLicenseUpdatedEvent, AssetEventDisplayDriver<SoftwareLicenseUpdatedEvent>>();
        services.AddActivity<SoftwareLicenseDeletedEvent, AssetEventDisplayDriver<SoftwareLicenseDeletedEvent>>();
        services.AddActivity<SoftwareLicenseExpiringEvent, AssetEventDisplayDriver<SoftwareLicenseExpiringEvent>>();
        services.AddActivity<AssetWarrantyExpiringEvent, AssetEventDisplayDriver<AssetWarrantyExpiringEvent>>();
        services.AddActivity<AssignSoftwareLicenseTask, AssignSoftwareLicenseTaskDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<SoftwareLicense>, SoftwareLicenseWorkflowHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAssetExpiryObserver, AssetExpiryWorkflowObserver>());
    }
}
