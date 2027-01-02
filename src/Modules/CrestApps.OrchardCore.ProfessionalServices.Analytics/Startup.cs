using CrestApps.Core.AI;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Suggestions;
using CrestApps.OrchardCore.AI.Suggestions.Core.Services;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Payments;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.BackgroundTasks;
using CrestApps.OrchardCore.Core.ModelBinding;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Dashboard;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Drivers;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Indexes;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Insights;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Migrations;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Navigation;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Recipes;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Reports;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Services;
using CrestApps.OrchardCore.ProfessionalServices.Analytics.Workflows;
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

/// <summary>
/// Starts workflows when a snapshot is kept.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<ProfessionalServicesKpiSnapshotTakenEvent, ProfessionalServicesKpiSnapshotTakenEventDisplayDriver>();
        services.AddScoped<IProfessionalServicesKpiSnapshotObserver, ProfessionalServicesKpiSnapshotWorkflowObserver>();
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
        => services.AddWorkflowActivitySchema<ProfessionalServicesKpiSnapshotTakenEventSchema>();
}

/// <summary>
/// Describes the insight settings to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class RecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<ISiteSettingsSchemaDefinition, ProfessionalServicesInsightSettingsSchema>();
}

/// <summary>
/// The professional services insights widget of the admin dashboard.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.AdminDashboard)]
public sealed class DashboardStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<ProfessionalServicesInsightsWidgetMigrations>();
        services.AddContentPart<ProfessionalServicesInsightsWidgetPart>()
            .UseDisplayDriver<ProfessionalServicesInsightsWidgetPartDisplayDriver>();
        services.AddScoped<IAuthorizationHandler, ProfessionalServicesInsightsWidgetAuthorizationHandler>();
    }
}

/// <summary>
/// Describes the professional services insights widget to CrestApps Recipes.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.AdminDashboard)]
public sealed class DashboardRecipesSchemaStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddScoped<IContentSchemaDefinition, ProfessionalServicesInsightsWidgetPartSchemaDefinition>();
}

/// <summary>
/// The AI explanation of an insight card, in AI Suggestions.
/// </summary>
[RequireFeatures(AISuggestionsConstants.Feature.Area)]
public sealed class AISuggestionsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddAISuggestionKind<ProfessionalServicesInsightExplanationKind>();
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
        var name = AISuggestionTool<ProfessionalServicesInsightExplanationKind>.ToolName(ProfessionalServicesInsightExplanationKind.KindName);

        // The tool joins the AI Suggestions Agent only while this module is on.
        services.AddAISuggestionsAgentTools(name);
        services.AddCoreAITool<AISuggestionTool<ProfessionalServicesInsightExplanationKind>>(name)
            .WithTitle(S["Explain a professional services insight"])
            .WithDescription(S["Drafts an explanation and a next step for a ticket volume spike or an agreement at risk; the card shows it once the user accepts it."])
            .WithCategory(S["Professional Services"])
            .AsWrite().RequirePolicy<AISuggestionToolPolicy<ProfessionalServicesInsightExplanationKind>>().Selectable();
    }
}
