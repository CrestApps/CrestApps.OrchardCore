using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.FollowUps;
using CrestApps.OrchardCore.Assets.Migrations;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.FollowUps;
using OrchardCore.DataSources;
using CrestApps.OrchardCore.Records;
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
/// Tells the people who manage assets that a software license expires soon, as a kind of follow-up.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
[RequireFeatures(FollowUpsConstants.Features.FollowUps)]
public sealed class SoftwareFollowUpsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAssetExpiryFollowUps();
        services.AddFollowUpKind<SoftwareLicenseFollowUpHandler>(AssetsConstants.FollowUpKinds.SoftwareLicenseExpiring, kind =>
        {
            kind.DisplayName = LocalizationSource.Create<SoftwareFollowUpsStartup>("Software license expiring");
            kind.Description = LocalizationSource.Create<SoftwareFollowUpsStartup>("Tells the people who manage assets that a software license expires soon. The days are counted from 90 days before the license's last day: 60 tells them 30 days before it, 90 on the day itself.");
            kind.DefaultOffsets = [.. AssetExpiryScheduler.DefaultOffsets];
        });
        services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<SoftwareLicense>, SoftwareLicenseFollowUpTrigger>());
        services.AddRecordSource<SoftwareLicenseRecordSource>();
        services.AddTimelineAccessProvider<SoftwareLicenseTimelineAccess>();
        services.AddResumableStep<SoftwareLicenseFollowUpsStep>();
        services.AddDataMigration<SoftwareLicenseFollowUpsMigrations>();
    }
}
