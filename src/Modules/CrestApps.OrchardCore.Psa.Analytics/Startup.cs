using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.Psa.Analytics.BackgroundTasks;
using CrestApps.OrchardCore.Psa.Analytics.Dashboard;
using CrestApps.OrchardCore.Psa.Analytics.Drivers;
using CrestApps.OrchardCore.Psa.Analytics.Indexes;
using CrestApps.OrchardCore.Psa.Analytics.Insights;
using CrestApps.OrchardCore.Psa.Analytics.Migrations;
using CrestApps.OrchardCore.Psa.Analytics.Navigation;
using CrestApps.OrchardCore.Psa.Analytics.Recipes;
using CrestApps.OrchardCore.Psa.Analytics.Reports;
using CrestApps.OrchardCore.Psa.Analytics.Services;
using CrestApps.OrchardCore.Psa.Analytics.Workflows;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Recipes.Core.Schemas.Workflows;
using CrestApps.OrchardCore.Reports;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using OrchardCore.BackgroundTasks;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.Psa.Analytics;

/// <summary>
/// Registers the KPI engine, the reports, the snapshots and their data source, the insight cards, and the permissions.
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
        services.AddIndexProvider<PsaInsightIndexProvider>();
        services.AddScoped<PsaInsightService>();
        services.AddScoped<PsaInsightAccess>();
        services.AddScoped<PsaInsightText>();
        services.AddScoped<PsaInsightExplainer>();
        services.AddScoped<IDisplayDriver<PsaInsight>, PsaInsightDisplayDriver>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBackgroundTask, PsaInsightBackgroundTask>());
        services.AddSiteDisplayDriver<PsaInsightSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(PsaAnalyticsConstants.SettingsGroupId, PsaAnalyticsPermissions.ManagePsaAnalyticsSettings);
        services.AddNavigationProvider<PsaAnalyticsAdminMenu>();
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

/// <summary>
/// Describes the insight settings to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ISiteSettingsSchemaDefinition, PsaInsightSettingsSchema>();
}

/// <summary>
/// The PSA insights widget of the admin dashboard.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AdminDashboard)]
public sealed class DashboardStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<PsaInsightsWidgetMigrations>();
        services.AddContentPart<PsaInsightsWidgetPart>()
            .UseDisplayDriver<PsaInsightsWidgetPartDisplayDriver>();
        services.AddScoped<IAuthorizationHandler, PsaInsightsWidgetAuthorizationHandler>();
    }
}

/// <summary>
/// Describes the PSA insights widget to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.AdminDashboard)]
public sealed class DashboardRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IContentSchemaDefinition, PsaInsightsWidgetPartSchemaDefinition>();
}

/// <summary>
/// The AI explanation of an insight card, in AI Suggestions.
/// </summary>
[RequireFeatures(AISuggestionsConstants.Feature.Area)]
public sealed class AISuggestionsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddAISuggestionKind<PsaInsightExplanationKind>();
}

/// <summary>
/// The AI explanation of an insight card as an AI tool, for the user who chats.
/// </summary>
[RequireFeatures(AISuggestionsConstants.Feature.Area, AIFeatureIds.Agent)]
public sealed class AISuggestionToolsStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="AISuggestionToolsStartup"/> class.
    /// </summary>
    public AISuggestionToolsStartup(IStringLocalizer<AISuggestionToolsStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        var name = AISuggestionTool<PsaInsightExplanationKind>.ToolName(PsaInsightExplanationKind.KindName);

        // The tool joins the AI Suggestions Agent only while this module is on.
        services.AddAISuggestionsAgentTools(name);
        services.AddCoreAITool<AISuggestionTool<PsaInsightExplanationKind>>(name)
            .WithTitle(S["Explain a PSA insight"])
            .WithDescription(S["Drafts an explanation and a next step for a ticket volume spike or an agreement at risk; the card shows it once the user accepts it."])
            .WithCategory(S["PSA"])
            .AsWrite().RequirePolicy<AISuggestionToolPolicy<PsaInsightExplanationKind>>().Selectable();
    }
}
