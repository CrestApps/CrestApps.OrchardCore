using CrestApps.OrchardCore.Invoicing.Reports;
using CrestApps.OrchardCore.Reports.DataSources;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Estimates;

[Feature(InvoicingConstants.Features.Estimates)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class EstimatesDataSourcesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IInvoicingReportDataSet, EstimatesReportDataSet>();
        services.AddScoped<IInvoicingReportDataSet, EstimateMarginsReportDataSet>();
    }
}
