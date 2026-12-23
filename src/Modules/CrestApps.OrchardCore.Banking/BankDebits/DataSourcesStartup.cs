using CrestApps.OrchardCore.Banking.BankDebits.Reports;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Banking.BankDebits;

/// <summary>
/// Adds the Bank debits data source.
/// </summary>
[Feature(BankDebitsConstants.Features.BankDebits)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    /// <inheritdoc />
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataSource<BankDebitsReportDataSource>();
        services.AddScoped<IBankDebitsReportDataSet, BankDebitsReportDataSet>();
    }
}
