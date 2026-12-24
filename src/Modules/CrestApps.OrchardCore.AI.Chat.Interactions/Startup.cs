using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Chat.Models;
using CrestApps.Core.AI.Models;
using CrestApps.Core.Data.YesSql;
using CrestApps.OrchardCore;
using CrestApps.OrchardCore.AI.Chat.Core;
using CrestApps.OrchardCore.AI.Chat.Interactions.Core;
using CrestApps.OrchardCore.AI.Chat.Interactions.Drivers;
using CrestApps.OrchardCore.AI.Chat.Interactions.Handlers;
using CrestApps.OrchardCore.AI.Chat.Interactions.Hubs;
using CrestApps.OrchardCore.AI.Chat.Interactions.Indexes;
using CrestApps.OrchardCore.AI.Chat.Interactions.Migrations;
using CrestApps.OrchardCore.AI.Chat.Interactions.Models;
using CrestApps.OrchardCore.AI.Chat.Interactions.Services;
using CrestApps.OrchardCore.AI.Chat.Interactions.ViewModels;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Services;
using CrestApps.OrchardCore.Core.ModelBinding;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.AI.Chat.Interactions;

/// <summary>
/// Registers services and configuration for this feature.
/// </summary>
public sealed class Startup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddInvariantNumberInputs();

        // The interaction's chat sends the image policy when a site turns it on.
        services.Configure<ChatImageContentSecurityPolicyShapeOptions>(options => options.ShapeTypes.Add("ChatInteractionChat"));

        // Register framework-level chat interaction handlers.
        services
            .AddCoreAIChatInteractions()
            .AddCoreAIChatInteractionStoresYesSql()
            .AddDataMigration<ChatInteractionMigrations>()
            .AddDataMigration<ChatInteractionPromptIndexMigrations>();

        // Once per tenant, after the chat interaction tables exist: turns on Orchard Core AI Agent on a site upgraded while a
        // chat interaction used AI tools that now need it.
        services.AddDataMigration<ChatInteractionAIAgentUpgradeMigrations>();

        // The AI chat shows the same queue, so it registers these texts as well.
        services.TryAddScoped<ChatQueueTexts>();

        services
            .AddScoped<IAuthorizationHandler, ChatInteractionAuthorizationHandler>()
            .AddPermissionProvider<ChatInteractionPermissionProvider>()
            .AddDisplayDriver<ChatInteraction, ChatInteractionDisplayDriver>()
            .AddDisplayDriver<ChatInteraction, ChatInteractionModelParametersDisplayDriver>()
            .AddDisplayDriver<ChatInteraction, ChatInteractionUtilityModelParametersDisplayDriver>()
            .AddDisplayDriver<ChatInteraction, ChatInteractionToolsDisplayDriver>()
            .AddDisplayDriver<ChatInteraction, ChatInteractionAgentsDisplayDriver>()
            .AddDisplayDriver<ChatInteractionListOptions, ChatInteractionListOptionsDisplayDriver>()
            .AddResourceConfiguration<ResourceManagementOptionsConfiguration>()
            .AddNavigationProvider<ChatInteractionsAdminMenu>()
            .AddDataMigration<DataSourceMetadataMigrations>();

        services
            .AddSiteDisplayDriver<ChatInteractionChatModeSettingsDisplayDriver>()
            .AddNavigationProvider<AISiteSettingsAdminMenu>();
        services.AddSiteSettingsPermission(AIConstants.AISettingsGroupId, AIPermissions.EditChatInteractions);

        // Configure RowLevelTabularBatchSettings from configuration.
        services.AddTransient<IConfigureOptions<RowLevelTabularBatchOptions>, RowLevelTabularBatchOptionsConfiguration>();

        // Chat Interaction notification transport and hub options.
        services.AddKeyedScoped<IChatNotificationTransport, ChatInteractionNotificationTransport>(ChatContextType.ChatInteraction);
        services.ConfigureCrestAppsChatHubOptions<ChatInteractionHub>();

        // Enables realtime (speech-to-speech) voice over the server-relay WebRTC transport, with automatic
        // WebSocket fallback. Idempotent when also registered by the AI Chat feature.
        services.AddWebRtcRealtimeTransport();

        // Lets a tenant mint its own short-lived TURN credentials from Cloudflare Realtime instead of
        // sharing the host's, falling back to the configured STUN and TURN servers while it has no token.
        services.AddTenantCloudflareRealtimeTurn();

        services.AddDisplayDriver<ChatInteraction, ChatInteractionConnectionDisplayDriver>();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.MapHub<ChatInteractionHub>(SignalRHubRoutes.GetHubPath<ChatInteractionHub>());
    }
}

/// <summary>
/// Registers services and configuration for the DataSource feature.
/// </summary>
[RequireFeatures(AIConstants.Feature.DataSources)]
public sealed class DataSourceStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDisplayDriver<ChatInteraction, ChatInteractionDataSourceDisplayDriver>();
    }
}

/// <summary>
/// Registers services and configuration for the AI Profile Builder feature.
/// </summary>
[Feature(ChatInteractionsConstants.Feature.ProfileBuilder)]
public sealed class ProfileBuilderStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddScoped<IProfileBuilderSessionStore, ProfileBuilderSessionStore>()
            .AddIndexProvider<ProfileBuilderSessionIndexProvider>()
            .AddDataMigration<ProfileBuilderSessionIndexMigrations>()
            .AddScoped<ProfileBuilderCoach>()
            .AddScoped<ProfileBuilderService>()
            .AddScoped<ProfileBuilderSimulator>()
            .AddDisplayDriver<ProfileBuilderSessionEntry, ProfileBuilderSessionEntryDisplayDriver>()
            .AddNavigationProvider<ProfileBuilderAdminMenu>();
    }
}

/// <summary>
/// Registers services and configuration for the ToolInstances feature.
/// </summary>
[RequireFeatures(AIConstants.Feature.ToolInstances)]
public sealed class ToolInstancesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDisplayDriver<ChatInteraction, ChatInteractionToolInstancesDisplayDriver>();
        services.AddScoped<IChatInteractionSettingsHandler, ChatInteractionToolInstancesSettingsHandler>();
    }
}

/// <summary>
/// Adds the persona picker to chat interactions when the Personas feature is enabled. Core saves the choice from the
/// <c>personaId</c> hub setting.
/// </summary>
[RequireFeatures(AIConstants.Feature.Personas)]
public sealed class PersonasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDisplayDriver<ChatInteraction, ChatInteractionPersonaDisplayDriver>();
    }
}
