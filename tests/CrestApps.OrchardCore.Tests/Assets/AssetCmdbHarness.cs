using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets;
using CrestApps.OrchardCore.Assets.Core.Indexes;
using CrestApps.OrchardCore.Assets.Core.Services;
using CrestApps.OrchardCore.Assets.Models;
using CrestApps.OrchardCore.Assets.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tests.Calendars;
using CrestApps.OrchardCore.YesSql.Core.Records;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Tests.Assets;

/// <summary>
/// Assets as configuration items on a real SQLite store: the asset tables and the shared record links, with the
/// relationship kinds registered.
/// </summary>
internal static class AssetCmdbHarness
{
    public static Task<CalendarTestHarness> CreateAsync(Action<IServiceCollection> configure = null)
        => CalendarTestHarness.CreateAsync(
            services =>
            {
                services.AddAssetsCore();
                services.AddSoftwareLicensesCore();
                services.TryAddEnumerable(ServiceDescriptor.Scoped<ICatalogEntryHandler<SoftwareLicense>, SoftwareLicenseHandler>());
                services.AddRecordLinks();
                services.AddAssetUsage<AssetRecordLinkUsage>();

                foreach (var (kind, inverse) in AssetLinkKinds.Stored)
                {
                    services.AddRecordLinkKind(kind, inverse, new global::OrchardCore.Localization.LocalizationSource(kind), new global::OrchardCore.Localization.LocalizationSource(inverse));
                }

                services.TryAddScoped<IAssetImpactService, AssetImpactService>();
                configure?.Invoke(services);
            },
            async schemaBuilder =>
            {
                await AssetsIndexSchema.CreateAsync(schemaBuilder);
                await AssetsIndexSchema.CreateSoftwareAsync(schemaBuilder);
                await RecordLinkIndexSchema.CreateAsync(schemaBuilder);
            },
            [
                new AssetTypeIndexProvider(),
                new AssetIndexProvider(),
                new AssetMeterReadingIndexProvider(),
                new AssetExternalKeyIndexProvider(),
                new SoftwareLicenseIndexProvider(),
                new SoftwareLicenseAssetIndexProvider(),
                new RecordLinkIndexProvider(),
            ],
            [AssetsConstants.CollectionName, RecordLinkConstants.CollectionName]);

    public static Task<AssetType> AddTypeAsync(CalendarTestHarness harness, string name = "Server")
        => harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<AssetTypeManager>();
            var type = await manager.NewAsync();

            type.Name = name;
            type.Category = AssetCategory.Equipment;
            await manager.CreateAsync(type);

            return type;
        });

    public static Task<Asset> AddAssetAsync(CalendarTestHarness harness, AssetType type, string name, Action<Asset> configure = null)
        => harness.RunAsync(async services =>
        {
            var manager = services.GetRequiredService<AssetManager>();
            var asset = await manager.NewAsync();

            asset.Name = name;
            asset.AssetTypeId = type.ItemId;
            configure?.Invoke(asset);
            await manager.CreateAsync(asset);

            return asset;
        });

    public static Task LinkAsync(CalendarTestHarness harness, Asset from, string kind, Asset to)
        => harness.RunAsync(services => services.GetRequiredService<IRecordLinkStore>().AddAsync(new RecordLink
        {
            From = new RecordRef(AssetsConstants.RecordKind, from.ItemId),
            To = new RecordRef(AssetsConstants.RecordKind, to.ItemId),
            Kind = kind,
        }, TestContext.Current.CancellationToken));
}
