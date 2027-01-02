using CrestApps.Core.Services;
using CrestApps.OrchardCore.Invoicing;
using CrestApps.OrchardCore.Projects.Reports;
using CrestApps.OrchardCore.Rates;
using CrestApps.OrchardCore.Timeline;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Projects;

/// <summary>
/// Exposes projects and their tasks as the Projects data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<ProjectsReportDataSource>()
            .AddScoped<IProjectsReportDataSet, ProjectsDataSet>()
            .AddScoped<IProjectsReportDataSet, ProjectTasksDataSet>()
            .AddScoped<IProjectsReportDataSet, ProjectBudgetLinesDataSet>()
            .AddScoped<IProjectsReportDataSet, ProjectBudgetsDataSet>()
            .AddScoped<IProjectsReportDataSet, ChangeOrdersDataSet>();
    }
}
