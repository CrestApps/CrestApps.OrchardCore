using CrestApps.Core.Services;
using CrestApps.OrchardCore.AccountingSync.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.DataSources;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.AccountingSync;

[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataSource<AccountingSyncDataSource>()
            .AddScoped<IAccountingSyncReportDataSet, AccountingSyncLogDataSet>()
            .AddScoped<IAccountingSyncReportDataSet, AccountingSyncLogAmountsDataSet>();
    }
}
