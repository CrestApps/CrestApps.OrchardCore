using CrestApps.Core.Services;
using CrestApps.OrchardCore.Assets.Reports;
using OrchardCore.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;
using Asset = CrestApps.OrchardCore.Assets.Models.Asset;

namespace CrestApps.OrchardCore.Assets;

/// <summary>
/// Adds the software licenses to the Assets data source.
/// </summary>
[Feature(AssetsConstants.Features.Software)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class SoftwareDataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IAssetsReportDataSet, SoftwareLicensesDataSet>();
}
