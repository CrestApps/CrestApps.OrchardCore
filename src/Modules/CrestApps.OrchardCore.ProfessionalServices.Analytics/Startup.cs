using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.BackgroundTasks;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Drivers;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Indexes;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Migrations;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Navigation;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Reports;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Users.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentManagement;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.ProfessionalServices.Analytics;

/// <summary>
/// Registers the KPI engine, the reports, the snapshots and their data source, the insight cards, and the permissions.
/// </summary>
public sealed class Startup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(ProfessionalServicesAnalyticsConstants.CollectionName));
        services.AddPermissionProvider<ProfessionalServicesAnalyticsPermissionProvider>();
        services.AddScoped<ProfessionalServicesKpiDataLoader>();
        services.AddScoped<ProfessionalServicesKpiService>();
        services.AddUserPrincipals();
        services.AddScoped<ProfessionalServicesKpiSnapshotService>();
        services.AddIndexProvider<KpiSnapshotIndexProvider>();
        services.AddDataMigration<ProfessionalServicesAnalyticsMigrations>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBackgroundTask, ProfessionalServicesKpiSnapshotBackgroundTask>());
        services.AddIndexProvider<InsightIndexProvider>();
        services.AddScoped<ProfessionalServicesInsightService>();
        services.AddScoped<ProfessionalServicesInsightAccess>();
        services.AddScoped<ProfessionalServicesInsightText>();
        services.AddScoped<ProfessionalServicesInsightExplainer>();
        services.AddScoped<IDisplayDriver<ProfessionalServicesInsight>, ProfessionalServicesInsightDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBackgroundTask, ProfessionalServicesInsightBackgroundTask>());
        services.AddSiteDisplayDriver<ProfessionalServicesInsightSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(ProfessionalServicesAnalyticsConstants.SettingsGroupId, ProfessionalServicesAnalyticsPermissions.ManageProfessionalServicesAnalyticsSettings);
        services.AddNavigationProvider<ProfessionalServicesAnalyticsAdminMenu>();
        services.AddMoneyFormatter();
        services
            .AddReport<ProfessionalServicesKpisReport>()
            .AddReport<ProfessionalServicesFinancialKpisReport>();
        services
            .AddDataSource<ProfessionalServicesAnalyticsReportDataSource>()
            .AddScoped<IProfessionalServicesAnalyticsReportDataSet, ProfessionalServicesKpiSnapshotsDataSet>()
            .AddScoped<IProfessionalServicesAnalyticsReportDataSet, ProfessionalServicesFinancialKpiSnapshotsDataSet>();
    }
}
