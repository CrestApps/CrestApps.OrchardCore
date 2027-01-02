using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Approvals;
using CrestApps.OrchardCore.TimeTracker.Approvals.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.TimeTracker.Approvals;

/// <summary>
/// Exposes time approvals and time entries as the Time Approval data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<TimeApprovalReportDataSource>()
            .AddScoped<ITimeApprovalReportDataSet, TimeApprovalComplianceDataSet>()
            .AddScoped<ITimeApprovalReportDataSet, TimeEntriesDataSet>();
    }
}
