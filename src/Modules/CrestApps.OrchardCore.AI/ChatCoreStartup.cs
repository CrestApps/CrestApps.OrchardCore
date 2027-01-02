using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Chat.Privacy;
using CrestApps.Core.AI.Chat.Services;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Services;
using CrestApps.Core.Data.YesSql;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Drivers;
using CrestApps.OrchardCore.AI.Handlers;
using CrestApps.OrchardCore.AI.Migrations;
using CrestApps.OrchardCore.AI.Services;
using CrestApps.OrchardCore.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.AI;

/// <summary>
/// Registers services and configuration for the ChatCore feature.
/// </summary>
[Feature(AIConstants.Feature.ChatCore)]
public sealed class ChatCoreStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddCoreAIChatSessionStoresYesSql()
            .AddScoped<IAIChatSessionManager, DefaultAIChatSessionManager>()
            .AddDataMigration<AIChatSessionIndexMigrations>();

        // Closing a session, after inactivity or as soon as its call ends.
        services.AddScoped<AIChatSessionCloser>();
        services.AddScoped<IAIChatSessionCloser>(sp => sp.GetRequiredService<AIChatSessionCloser>());
        services.AddJob<AIChatSessionCloseJob>(AIChatSessionCloseJob.Name, AIChatSessionCloseJob.Describe)
            .ReplaceBackgroundTask(AIChatSessionCloseJob.Name, "CrestApps.OrchardCore.AI.Services.AIChatSessionCloseBackgroundTask");

        // Privacy: redacting or stripping ended conversations, and deleting those past the profile's retention.
        services.AddCoreAIConversationPrivacy();
        services.AddScoped<IAIConversationPrivacyHandler, AIConversationEvaluationPrivacyHandler>();
        services.AddScoped<IAIConversationPrivacyHandler, AISiteNamePrivacyHandler>();
        services.AddJob<AIConversationPrivacyJob>(AIConversationPrivacyJob.Name, AIConversationPrivacyJob.Describe)
            .ReplaceBackgroundTask(AIConversationPrivacyJob.Name, "CrestApps.OrchardCore.AI.Services.AIConversationPrivacyBackgroundTask");

        services.AddDisplayDriver<AIProfile, AIProfileResponseHandlerDisplayDriver>();

        // Register the AI chat session prompt store.
        services
            .AddDataMigration<AIChatSessionPromptIndexMigrations>()
            .AddDataMigration<AIChatSessionPromptDataMigrations>()
            .AddDataMigration<AIChatSessionV1PromptDataMigrations>();

        services.AddCoreAIChatSessionProcessing();

        // A job closes inactive sessions, on one server, instead of an IHostedService on each,
        // so remove the framework's hosted service and runner.
        services.RemoveAll<AIChatSessionCloseRunner>();

        var hostedServiceDescriptor = services.FirstOrDefault(d =>
            d.ServiceType == typeof(IHostedService) &&
            d.ImplementationType == typeof(AIChatSessionCloseBackgroundService));

        if (hostedServiceDescriptor is not null)
        {
            services.Remove(hostedServiceDescriptor);
        }

        // Register orchestration services for AI Profile chat
        services.AddDisplayDriver<AIProfileTemplate, ProfileTemplateDisplayDriver>();

        // Register the default orchestrator settings UI.
        services.AddSiteDisplayDriver<DefaultOrchestratorSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(AIConstants.AISettingsGroupId, AIPermissions.ManageAIProfiles);
        services.AddNavigationProvider<AISiteSettingsAdminMenu>();

        services.AddResourceConfiguration<ResourceManagementOptionsConfiguration>();
    }
}
