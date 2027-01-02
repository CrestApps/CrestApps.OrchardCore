using CrestApps.OrchardCore.Tickets.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Templates;

/// <summary>
/// The ticket templates data set of the Tickets data source.
/// </summary>
[Feature(TicketsConstants.Features.Templates)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class TemplatesDataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ITicketReportDataSet, TicketTemplatesReportDataSet>();
}
