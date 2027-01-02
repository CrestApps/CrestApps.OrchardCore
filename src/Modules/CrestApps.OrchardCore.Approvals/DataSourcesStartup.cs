using CrestApps.Core.Services;
using CrestApps.OrchardCore.Approvals.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Approvals;

/// <summary>
/// Adds the Approvals data source.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataSource<ApprovalsReportDataSource>();
        services.AddScoped<IApprovalsReportDataSet, ApprovalRequestsReportDataSet>();
        services.AddScoped<IApprovalsReportDataSet, ApprovalDelegationsReportDataSet>();
    }
}
