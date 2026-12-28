using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Indexes;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Drivers;
using CrestApps.OrchardCore.AI.Endpoints.Api;
using CrestApps.OrchardCore.AI.Migrations;
using CrestApps.OrchardCore.AI.Reports;
using CrestApps.OrchardCore.AI.Services;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI;

/// <summary>
/// Registers the AI Quality feature: simulation test cases and their runs.
/// </summary>
[Feature(AIConstants.Feature.Quality)]
public sealed class QualityStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddScoped<IAITestCaseStore, AITestCaseStore>()
            .AddScoped<IAITestRunStore, AITestRunStore>()
            .AddScoped<AITestRunner>()
            .AddScoped<IAIQACohortStore, AIQACohortStore>()
            .AddScoped<AIQACohortEvaluator>()
            .AddScoped<AIConversationKnowledgeCollector>()
            .AddScoped<AIQADashboardService>()
            .AddScoped<IAIQADashboardService>(serviceProvider => serviceProvider.GetRequiredService<AIQADashboardService>())
            .AddIndexProvider<AIQACohortIndexProvider>()
            .AddDisplayDriver<AIQACohort, AIQACohortDisplayDriver>()
            .AddScoped<IAIAlertRuleStore, AIAlertRuleStore>()
            .AddScoped<AIAlertRuleEvaluator>()
            .AddScoped<AIAlertRuleNotifier>()
            .AddIndexProvider<AIAlertRuleIndexProvider>()
            .AddDisplayDriver<AIAlertRule, AIAlertRuleDisplayDriver>()
            .AddIndexProvider<AITestIndexProvider>()
            .AddIndexProvider<AITestRunIndexProvider>()
            .AddDataMigration<AIQualityIndexMigrations>()
            .AddDisplayDriver<AITestCase, AITestCaseDisplayDriver>()
            .AddDisplayDriver<AITestRun, AITestRunDisplayDriver>()
            .AddDisplayDriver<AIChatSessionEntry, AIChatSessionEntryTestDisplayDriver>()
            .AddNavigationProvider<AIQualityAdminMenu>()
            .AddPermissionProvider<AIQualityPermissionsProvider>();

        services.TryAddScoped<AIProfileVersionCopies>();
        services.AddJob<AITestRunJob>(AITestRunJob.Name, AITestRunJob.Describe)
            .ReplaceBackgroundTask(AITestRunJob.Name, "CrestApps.OrchardCore.AI.Services.AITestRunBackgroundTask");
        services.AddJob<AIQACohortJob>(AIQACohortJob.Name, AIQACohortJob.Describe)
            .ReplaceBackgroundTask(AIQACohortJob.Name, "CrestApps.OrchardCore.AI.Services.AIQACohortBackgroundTask");
        services.AddJob<AIAlertRuleJob>(AIAlertRuleJob.Name, AIAlertRuleJob.Describe)
            .ReplaceBackgroundTask(AIAlertRuleJob.Name, "CrestApps.OrchardCore.AI.Services.AIAlertRuleBackgroundTask");
    }
}

/// <summary>
/// Publishes the QA dashboard as a report, with its QA cohort filter, while Reports is enabled.
/// </summary>
[Feature(AIConstants.Feature.Quality)]
[RequireFeatures(ReportsConstants.Feature)]
public sealed class QualityReportsStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddReport<AIQualityReport>()
            .AddDisplayDriver<ReportFilter, AIQACohortReportFilterDisplayDriver>();
    }
}

/// <summary>
/// Maps the AI tests API when both the AI Quality and the AI Chat WebAPI features are on.
/// </summary>
[RequireFeatures(AIConstants.Feature.Quality, AIConstants.Feature.ChatApi)]
public sealed class QualityApiStartup : StartupBase
{
    /// <inheritdoc/>
    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
        => routes.MapAITestsApi();
}
