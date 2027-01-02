using CrestApps.Core.Services;
using CrestApps.OrchardCore.Agreements;
using CrestApps.OrchardCore.Expenses.Reports;
using CrestApps.OrchardCore.Projects;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Expenses;

/// <summary>
/// Exposes expense reports and expenses as the Expenses data source, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<ExpensesReportDataSource>()
            .AddScoped<IExpensesReportDataSet, ExpenseReportsDataSet>()
            .AddScoped<IExpensesReportDataSet, ExpenseItemsDataSet>();
    }
}
