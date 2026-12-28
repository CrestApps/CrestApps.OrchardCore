using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat.AGUI;
using CrestApps.Core.AI.Chat.Privacy;
using CrestApps.Core.AI.Chat.Security;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Security;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Chat.Core;
using CrestApps.OrchardCore.AI.Chat.Core.Hubs;
using CrestApps.OrchardCore.AI.Chat.Core.Services;
using CrestApps.OrchardCore.AI.Chat.Drivers;
using CrestApps.OrchardCore.AI.Chat.Filters;
using CrestApps.OrchardCore.AI.Chat.Handlers;
using CrestApps.OrchardCore.AI.Chat.Hubs;
using CrestApps.OrchardCore.AI.Chat.Migrations;
using CrestApps.OrchardCore.AI.Chat.Models;
using CrestApps.OrchardCore.AI.Chat.Recipes.Schemas;
using CrestApps.OrchardCore.AI.Chat.Reports;
using CrestApps.OrchardCore.AI.Chat.Schemas;
using CrestApps.OrchardCore.AI.Chat.Services;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Models;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Services;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Recipes.Core;
using CrestApps.OrchardCore.Reports;
using CrestApps.OrchardCore.Reports.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Handlers;
using OrchardCore.Data.Migration;
using OrchardCore.DataSources;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.RateLimits;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Chat;

/// <summary>
/// Registers services and configuration for this feature.
/// </summary>
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        // Chat notification services and hub options.
        // Action handlers and sender are registered by the framework (AddChatNotificationServices).
        // Only the OC-specific transport is registered here.
        services.AddCoreAIChatNotifications();

        // The chat interactions show the same queue, so they register these texts as well.
        services.TryAddScoped<ChatQueueTexts>();

        services
            .AddPermissionProvider<ChatSessionPermissionProvider>()
            .AddPermissionProvider<ChatAnalyticsPermissionProvider>()
            .AddScoped<AIChatProfileAccessEvaluator>()
            .AddScoped<AIChatUIConfiguration>()
            .AddSingleton<IAIProfileAdminMenuCacheService, DefaultAIProfileAdminMenuCacheService>()
            .AddScoped<ICatalogEntryHandler<AIProfile>, AIProfileAdminMenuCacheHandler>()
            .AddDisplayDriver<AIChatSessionListOptions, AIChatSessionListOptionsDisplayDriver>()
            .AddDisplayDriver<AIChatSession, AIChatSessionDisplayDriver>()
            .AddDisplayDriver<AIChatSessionEntry, AIChatSessionEntryDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfileMenuDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplateMenuDisplayDriver>()
            .AddNavigationProvider<ChatAdminMenu>()
            .AddDisplayDriver<AIProfile, AIProfileSessionSettingsDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfileContactMemoryDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfileDataPrivacyDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplateSessionSettingsDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfileDataExtractionDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplateDataExtractionDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfilePostSessionDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplatePostSessionDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfileChatModeDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplateChatModeDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfilePromptSecurityDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplatePromptSecurityDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfileGuardrailDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfileDisplayDriver>()
            .AddSiteDisplayDriver<PromptSecurityOptionsDisplayDriver>()
            .AddSiteDisplayDriver<AIVisitorIdentityOptionsDisplayDriver>()
            .AddNavigationProvider<AISiteSettingsAdminMenu>()
            .AddTransient<IConfigureOptions<PromptSecurityOptions>, PromptSecurityOptionsConfiguration>()
            .AddTransient<IConfigureOptions<AIVisitorIdentityOptions>, AIVisitorIdentityOptionsConfiguration>();
        services.AddSiteSettingsPermission(AIConstants.AISettingsGroupId, AIPermissions.ManageAIProfiles);

        services.AddKeyedScoped<IChatNotificationTransport, AIChatNotificationTransport>(ChatContextType.AIChatSession);
        services.ConfigureCrestAppsChatHubOptions<AIChatHub>();

        // Enables realtime (speech-to-speech) voice over the server-relay WebRTC transport, with automatic
        // WebSocket fallback. The realtime hubs advertise WebRTC to the browser when this is registered.
        services.AddWebRtcRealtimeTransport();

        // Lets a tenant mint its own short-lived TURN credentials from Cloudflare Realtime instead of
        // sharing the host's, falling back to the configured STUN and TURN servers while it has no token.
        services.AddTenantCloudflareRealtimeTurn();

        // The usage report asks for voice session summaries whether or not the analytics feature that keeps them
        // is on; until it is, there are none.
        services.TryAddScoped<IAIVoiceSessionSummaryStore, NullAIVoiceSessionSummaryStore>();

        // Lives in AI Chat, not in the AI Usage Analytics feature, because it is what enables that feature.
        services.AddDataMigration<AIUsageAnalyticsFeatureMigrations>();

        services.AddDataProtection();
        services.AddTenantRemoteAddressProtector();
        services.AddOptions<AIVisitorIdentityOptions>();
        services.Replace(ServiceDescriptor.Singleton<IAIVisitorIdentityResolver, DefaultAIVisitorIdentityResolver>());
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        app.UseAIAnonymousVisitorCookie();
        routes.MapHub<AIChatHub>(SignalRHubRoutes.GetHubPath<AIChatHub>());
    }
}

/// <summary>
/// Registers services and configuration for the Widgets feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Widgets)]
public sealed class WidgetsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddContentPart<AIProfilePart>()
            .UseDisplayDriver<AIChatProfilePartDisplayDriver>();

        // A published widget puts its profile in front of site visitors.
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAIProfileReachProvider, PublishedContentAIProfileReachProvider>());
        services.AddScoped<IContentHandler, AIProfilePartReachWarningHandler>();

        services.AddDataMigration<AIChatMigrations>();
    }
}

/// <summary>
/// Registers services and configuration for the AdminWidget feature.
/// </summary>
[Feature(AIConstants.Feature.ChatAdminWidget)]
public sealed class AdminWidgetStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddSiteDisplayDriver<AIChatAdminWidgetSettingsDisplayDriver>()
            .AddNavigationProvider<AISiteSettingsAdminMenu>();
        services.AddSiteSettingsPermission(AIConstants.AISettingsGroupId, AIPermissions.ManageAIProfiles);

        services.AddScoped<IAIChatPageContextProvider, SitePageContextProvider>();

        services.Configure<MvcOptions>(options =>
        {
            options.Filters.Add<AIChatAdminWidgetFilter>();
        });
    }
}

/// <summary>
/// Tells the admin chat widget which content item the user is editing, when Orchard Core's Contents feature is on.
/// </summary>
[Feature(AIConstants.Feature.ChatAdminWidget)]
[RequireFeatures(OrchardCoreFeatureIds.Contents)]
public sealed class AdminWidgetContentsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IAIChatPageContextProvider, ContentItemPageContextProvider>();
    }
}

/// <summary>
/// Maps the AG-UI endpoint, through which any AG-UI client runs the AI chat profiles over HTTP and Server-Sent
/// Events, when the AI Chat API is on.
/// </summary>
[RequireFeatures(AIConstants.Feature.ChatApi)]
public sealed class AGUIEndpointStartup : StartupBase
{
    /// <summary>
    /// The route of the AG-UI endpoint, next to the other AI APIs.
    /// </summary>
    public const string RoutePattern = "api/ai/v1/agui";

    public override void ConfigureServices(IServiceCollection services)
    {
        // Tools an AG-UI client declares are offered only by the profiles that allow them.
        services
            .AddDisplayDriver<AIProfile, AIProfileClientToolsDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplateClientToolsDisplayDriver>();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        // The hub authorizes the profile and the session; the endpoint only needs an authenticated API caller (an AI API
        // key or a bearer token), and answers others with 401. It reads JSON only, which a cross-site page cannot send
        // without the browser asking first, so it needs no antiforgery token. The chat UI and the widgets use the hub.
        routes.MapAGUIChat<AIChatHub, CrestApps.OrchardCore.AI.Chat.Hubs.IAIChatHubClient>(RoutePattern)
            .RequireAuthorization(new AuthorizeAttribute { AuthenticationSchemes = AIApiKeys.ApiSchemes })
            .WithRateLimitGroup(AIConstants.RateLimitGroups.ChatApi);
    }
}

/// <summary>
/// Registers services and configuration for the ChatAnalyticsUI feature.
/// </summary>
[Feature(AIConstants.Feature.ChatAnalytics)]
public sealed class ChatAnalyticsUIStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataMigration<AIChatSessionExtractedDataMigrations>()
            .AddScoped<IAIConversationPrivacyHandler, AIChatSessionExtractedDataPrivacyHandler>()
            .AddDisplayDriver<AIProfile, AIProfileAnalyticsDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplateAnalyticsDisplayDriver>()
            .AddScoped<IAIChatSessionEventReader, YesSqlAIChatSessionEventReader>();

        // The feature depends on Reports, which lists, renders and exports these reports.
        services
            .AddReport<AIChatSessionAnalyticsReport>()
            .AddReport<AIChatExtractedDataReport>()
            .AddReport<AIChatConversionGoalsReport>();
    }
}

/// <summary>
/// Registers services and configuration for the AI Usage Analytics feature. Usage is recorded only while this
/// feature is enabled.
/// </summary>
[Feature(AIConstants.Feature.UsageAnalytics)]
public sealed class UsageAnalyticsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCoreAIUsageTracking();

        // The feature depends on Reports, which lists, renders and exports the usage report.
        services
            .AddReport<AIUsageAnalyticsReport>()
            .AddDisplayDriver<ReportFilter, AIUsageGroupingReportFilterDisplayDriver>();
    }
}

/// <summary>
/// Adds the AI profile filter to the AI chat reports that list it. Both analytics features use it and either may be
/// enabled alone, so it is registered once, whenever Reports is on.
/// </summary>
[RequireFeatures(ReportsConstants.Feature)]
public sealed class ReportFiltersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDisplayDriver<ReportFilter, AIChatProfileReportFilterDisplayDriver>();
}

/// <summary>
/// Exposes AI chat sessions as a data source of Orchard Core, for reports and data pipelines.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class DataSourcesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddScoped<IAIChatReportDataSet, AIChatSessionsReportDataSet>()
            .AddDataSource<AIChatReportDataSource>();
    }
}

/// <summary>
/// Adds the data sets of the records the analytics feature keeps to the AI chat data source: the chat session
/// metrics, and the AI usage (every metered AI request and every AI voice session summary). The feature indexes the
/// usage records, so their data sets are listed only while it is on.
/// </summary>
[Feature(AIConstants.Feature.ChatAnalytics)]
[RequireFeatures(OrchardCoreFeatureIds.DataPipelinesCore)]
public sealed class ChatAnalyticsDataSourcesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddScoped<IAIChatReportDataSet, AIChatSessionMetricsReportDataSet>()
            .AddScoped<IAIChatReportDataSet, AICompletionUsageReportDataSet>()
            .AddScoped<IAIChatReportDataSet, AIVoiceUsageReportDataSet>()
            .AddScoped<IAIChatReportDataSet, AIConversationEvaluationsReportDataSet>();
    }
}

/// <summary>
/// Registers recipe schema contributors for the AI Chat widget feature.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area, OrchardCoreFeatureIds.Widgets)]
public sealed class RecipesSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContentSchemaDefinition, AIProfilePartSchemaDefinition>();
    }
}

/// <summary>
/// Registers recipe schema contributors for AI chat site settings.
/// </summary>
[RequireFeatures(CrestAppsRecipesConstants.Feature.Area)]
public sealed class SiteSettingsRecipesSchemaStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ISiteSettingsSchemaDefinition, PromptSecurityOptionsSchema>();
        services.AddScoped<ISiteSettingsSchemaDefinition, AIVisitorIdentityOptionsSchema>();
    }
}

/// <summary>
/// Registers the drivers that remember the post-session work first, before every other profile and template driver.
/// </summary>
public sealed class PostSessionIdentitySnapshotStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => int.MinValue / 2;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDisplayDriver<AIProfile, AIProfilePostSessionWorkSnapshotDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplatePostSessionWorkSnapshotDisplayDriver>();
    }
}

/// <summary>
/// Registers the "Run post-session tasks as" editors last, so they see every change the other drivers made.
/// </summary>
public sealed class PostSessionIdentityEditorStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => int.MaxValue / 2;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDisplayDriver<AIProfile, AIProfilePostSessionIdentityDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplatePostSessionIdentityDisplayDriver>();
    }
}
