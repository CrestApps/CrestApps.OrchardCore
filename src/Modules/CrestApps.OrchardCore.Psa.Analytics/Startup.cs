using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Psa.Analytics.BackgroundTasks;
using CrestApps.OrchardCore.Psa.Analytics.Indexes;
using CrestApps.OrchardCore.Psa.Analytics.Migrations;
using CrestApps.OrchardCore.Psa.Analytics.Reports;
using CrestApps.OrchardCore.Psa.Analytics.Services;
using CrestApps.OrchardCore.Psa.Analytics.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Reports;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.Modules;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Psa.Analytics;

/// <summary>
/// Registers the KPI engine, the reports, the snapshots and their data source, and the permissions.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(PsaAnalyticsConstants.CollectionName));
        services.AddPermissionProvider<PsaAnalyticsPermissionProvider>();
        services.AddScoped<PsaKpiDataLoader>();
        services.AddScoped<PsaKpiService>();
        services.AddScoped<PsaKpiSnapshotService>();
        services.AddIndexProvider<PsaKpiSnapshotIndexProvider>();
        services.AddDataMigration<PsaAnalyticsMigrations>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBackgroundTask, PsaKpiSnapshotBackgroundTask>());
        services.AddMoneyFormatter();
        services
            .AddReport<PsaKpisReport>()
            .AddReport<PsaFinancialKpisReport>();
        services
            .AddDataSource<PsaAnalyticsReportDataSource>()
            .AddScoped<IPsaAnalyticsReportDataSet, PsaKpiSnapshotsDataSet>()
            .AddScoped<IPsaAnalyticsReportDataSet, PsaFinancialKpiSnapshotsDataSet>();
    }
}

/// <summary>
/// Starts workflows when a snapshot is kept.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<PsaKpiSnapshotTakenEvent, PsaKpiSnapshotTakenEventDisplayDriver>();
        services.AddScoped<IPsaKpiSnapshotObserver, PsaKpiSnapshotWorkflowObserver>();
    }
}

/// <summary>
/// Describes the snapshot event to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsRecipeSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddWorkflowActivitySchema<PsaKpiSnapshotTakenEventSchema>();
}
