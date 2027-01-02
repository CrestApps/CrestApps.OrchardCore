using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.FollowUps;
using CrestApps.OrchardCore.Assets.Migrations;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.FollowUps;
using OrchardCore.DataSources;
using CrestApps.OrchardCore.Timeline;
using CrestApps.OrchardCore.YesSql.Core.Upgrades;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data.Migration;
using OrchardCore.Localization;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Tells the people who manage assets that a warranty ends soon, as a kind of follow-up.
/// </summary>
[RequireFeatures(FollowUpsConstants.Features.FollowUps)]
public sealed class FollowUpsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAssetExpiryFollowUps();
        services.AddFollowUpKind<AssetWarrantyFollowUpHandler>(AssetsConstants.FollowUpKinds.WarrantyEnding, kind =>
        {
            kind.DisplayName = LocalizationSource.Create<FollowUpsStartup>("Asset warranty ending");
            kind.Description = LocalizationSource.Create<FollowUpsStartup>("Tells the people who manage assets that a warranty ends soon. The days are counted from 90 days before the warranty's last day: 60 tells them 30 days before it, 90 on the day itself.");
            kind.DefaultOffsets = [.. AssetExpiryScheduler.DefaultOffsets];
        });
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<Asset>, AssetWarrantyFollowUpTrigger>());
        services.AddTimelineAccessProvider<AssetTimelineAccess>();
        services.AddResumableStep<AssetWarrantyFollowUpsStep>();
        services.AddDataMigration<AssetWarrantyFollowUpsMigrations>();
    }
}
