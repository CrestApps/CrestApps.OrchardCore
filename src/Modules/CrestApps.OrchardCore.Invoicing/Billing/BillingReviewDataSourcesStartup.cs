using CrestApps.OrchardCore.Invoicing.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Invoicing.Billing;

/// <summary>
/// Adds the billing review items to the invoicing data source, for reports and data pipelines.
/// </summary>
[Feature(InvoicingConstants.Features.Billing)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class BillingReviewDataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IInvoicingReportDataSet, BillingReviewItemsReportDataSet>();
    }
}
