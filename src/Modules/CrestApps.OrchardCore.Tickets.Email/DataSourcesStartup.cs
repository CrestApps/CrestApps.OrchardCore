using CrestApps.Core.Services;
using CrestApps.OrchardCore.Tickets.Email.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Email;

/// <summary>
/// Exposes the e-mail address mappings as the Ticket E-mail data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services
            .AddDataSource<TicketEmailReportDataSource>()
            .AddScoped<ITicketEmailReportDataSet, TicketEmailAddressesDataSet>();
}
