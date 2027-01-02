using CrestApps.OrchardCore.Tickets.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Tickets.Recurring;

/// <summary>
/// The recurring tickets data set of the Tickets data source.
/// </summary>
[Feature(TicketsConstants.Features.Recurring)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class RecurringDataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ITicketReportDataSet, RecurringTicketSchedulesReportDataSet>();
}
