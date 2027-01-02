using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Relationships;
using OrchardCore.DataSources;
using CrestApps.OrchardCore.Records;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Localization;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Registers Asset Relationships: the relationship kinds between configuration items and the Relationships card of an
/// asset's page with what a failure would impact.
/// </summary>
[Feature(AssetsConstants.Features.Relationships)]
public sealed class RelationshipsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecordLinkKind(AssetLinkKinds.DependsOn, AssetLinkKinds.DependedOnBy, LocalizationSource.Create<RelationshipsStartup>("Depends on"), LocalizationSource.Create<RelationshipsStartup>("Needed by"));
        services.AddRecordLinkKind(AssetLinkKinds.RunsOn, AssetLinkKinds.Hosts, LocalizationSource.Create<RelationshipsStartup>("Runs on"), LocalizationSource.Create<RelationshipsStartup>("Hosts"));
        services.AddRecordLinkKind(AssetLinkKinds.ConnectedTo, AssetLinkKinds.ConnectedTo, LocalizationSource.Create<RelationshipsStartup>("Connected to"));
        services.AddRecordLinkKind(AssetLinkKinds.InstalledOn, AssetLinkKinds.HasInstalled, LocalizationSource.Create<RelationshipsStartup>("Installed on"), LocalizationSource.Create<RelationshipsStartup>("Has installed"));
        services.AddRecordLinkKind(AssetLinkKinds.Contains, AssetLinkKinds.ContainedIn, LocalizationSource.Create<RelationshipsStartup>("Contains"), LocalizationSource.Create<RelationshipsStartup>("Contained in"));
        services.AddRecordLinkKind(AssetLinkKinds.BackedUpBy, AssetLinkKinds.BacksUp, LocalizationSource.Create<RelationshipsStartup>("Backed up by"), LocalizationSource.Create<RelationshipsStartup>("Backs up"));
        services.AddDisplayDriver<Asset, AssetRelationshipsDisplayDriver>();
    }
}
