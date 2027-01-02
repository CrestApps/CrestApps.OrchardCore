using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Reports;
using OrchardCore.DataSources;
using CrestApps.OrchardCore.Timeline;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Exposes the assets and software licenses as the Assets data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddDataSource<AssetsReportDataSource>()
            .AddScoped<IAssetsReportDataSet, AssetRegisterDataSet>();
}
