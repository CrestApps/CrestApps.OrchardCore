using OrchardCore.Environment.Shell.Configuration;
using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Agents;
using CrestApps.Core.AI.Chat;
using CrestApps.Core.AI.Chat.Privacy;
using CrestApps.Core.AI.Chat.Services;
using CrestApps.Core.AI.Completions;
using CrestApps.Core.AI.Guardrails;
using CrestApps.Core.AI.Models;
using CrestApps.Core.AI.Orchestration;
using CrestApps.Core.AI.Profiles;
using CrestApps.Core.AI.Services;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.AI.Tooling.Instances;
using CrestApps.Core.AI.Tooling.Instances.Documentation;
using CrestApps.Core.AI.Tooling.Parameters;
using CrestApps.Core.Data.YesSql;
using CrestApps.Core.Data.YesSql.Indexes.AIChat;
using CrestApps.Core.Data.YesSql.Services;
using CrestApps.Core.Services;
using CrestApps.Core.Templates.Extensions;
using CrestApps.OrchardCore;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.AI.Core.ApiKeys;
using CrestApps.OrchardCore.AI.Core.Conversations;
using CrestApps.OrchardCore.AI.Core.Handlers;
using CrestApps.OrchardCore.AI.Core.Indexes;
using CrestApps.OrchardCore.AI.Core.Services;
using CrestApps.OrchardCore.AI.Core.Workflows;
using CrestApps.OrchardCore.AI.Deployments.Drivers;
using CrestApps.OrchardCore.AI.Deployments.Sources;
using CrestApps.OrchardCore.AI.Deployments.Steps;
using CrestApps.OrchardCore.AI.Drivers;
using CrestApps.OrchardCore.AI.Endpoints;
using CrestApps.OrchardCore.AI.Endpoints.Api;
using CrestApps.OrchardCore.AI.Handlers;
using CrestApps.OrchardCore.AI.Migrations;
using CrestApps.OrchardCore.AI.Prompting;
using CrestApps.OrchardCore.AI.Providers;
using CrestApps.OrchardCore.AI.Recipes;
using CrestApps.OrchardCore.AI.Services;
using CrestApps.OrchardCore.AI.Tools.Drivers;
using CrestApps.OrchardCore.AI.Tools.Handlers;
using CrestApps.OrchardCore.AI.Tools.Services;
using CrestApps.OrchardCore.AI.ViewModels;
using CrestApps.OrchardCore.AI.Workflows.Drivers;
using CrestApps.OrchardCore.AI.Workflows.Flows;
using CrestApps.OrchardCore.AI.Workflows.Models;
using CrestApps.OrchardCore.AI.Workflows.Services;
using CrestApps.OrchardCore.AI.Workflows.Tools;
using CrestApps.OrchardCore.AI.Filters;
using CrestApps.OrchardCore.Core;
using CrestApps.OrchardCore.Core.Handlers;
using CrestApps.OrchardCore.Core.Migrations;
using CrestApps.OrchardCore.Webhooks.Core;
using CrestApps.OrchardCore.Core.Services;
using Fluid;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.BackgroundTasks;
using OrchardCore.RateLimits;
using CrestApps.OrchardCore.Core.Throttling;
using Microsoft.Extensions.Configuration;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Scripting;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.AI;

/// <summary>
/// Registers services and configuration for this feature.
/// </summary>
public sealed class Startup : StartupBase
{
    // The rules every code-defined agent follows, in this site's words: a tool the agent lacks may belong to a feature that
    // is turned off.
    private const string AgentSharedInstructions =
        "How you work:\n" +
        "- Look things up with your tools before you change them, and use the ids they return. Never guess an id or a name.\n" +
        "- Do only what the job asks. When it leaves out something you need and your tools can't find it, say what is missing instead of guessing.\n" +
        "- When part of the job needs a tool you don't have, say that this part isn't available on this site, maybe because its feature is turned off. Don't say you couldn't retrieve it.\n" +
        "- Some tools ask the person for approval before they run. When a tool says you are not allowed, or that nothing was changed, report that as it is and don't look for a way around it.\n" +
        "- When you are done, say what you changed or found, with names and ids, in a few plain sentences. Never say something was done when a tool said it wasn't.";

    private readonly IShellConfiguration _shellConfiguration;

    /// <summary>
    /// Initializes a new instance of the <see cref="Startup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The tenant's configuration, which the host's operator controls.</param>
    public Startup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        // Which addresses AI connections, crawlers and providers may reach is the host operator's choice.
        services.Configure<AIEgressOptions>(_shellConfiguration.GetSection(AIEgressOptions.SectionName));
        services.AddScoped<IAIEndpointPolicy, AIEndpointPolicy>();

        // Every model provider needs this feature, so their clients refuse the site's own network at connect whichever other
        // AI features are on, for the connections in the configuration files too.
        services.AddAIEgressGuards();

        // Pages that render chat can limit where images and media may load from (opt in), so model output can't send data
        // out in an image or audio URL; the header is sent when a chat shape is displayed, a cached one included.
        services.AddChatImageContentSecurityPolicy(_shellConfiguration.GetSection(ChatImageContentSecurityPolicyOptions.SectionName), _shellConfiguration["OrchardCore_Media:CdnBaseUrl"]);

        // Data migrations that skip records show the people who manage AI profiles a warning on admin pages until it is dismissed.
        services.AddMigrationSkipLog();
        services.Configure<MvcOptions>(options => options.Filters.Add<MigrationSkipNoticeFilter>(order: -1000));

        // Visitor addresses are hashed with a random key kept in the tenant's database.
        services.AddTenantRemoteAddressProtector();

        services.AddAICoreServices()
            .AddCoreAIServicesStoresYesSql()
            // Has to follow the YesSql stores: they bind the connection and deployment catalogs to the
            // database alone, which hides configuration-backed entries from everything that resolves a
            // catalog instead of a store.
            .AddMultiSourceAICatalogs()
            .AddDataMigration<AIDeploymentIndexMigrations>()
            .AddDataMigration<AIProfileIndexMigrations>()
            .AddDataMigration<AIProviderConnectionIndexMigrations>()
            .AddCatalogManagers()
            .TryAddScoped<IStoreCommitter, YesSqlStoreCommitter>();

        services.AddSingleton<TimeProvider, ClockTimeProviderAdapter>();

        // Register embedded templates from this module so they are always
        // available, even when the Templating feature is not enabled.
        services.AddTemplatesFromAssembly(typeof(Startup).Assembly);
        services.AddPermissionProvider<AIPermissionsProvider>();

        services
            .AddCatalogs()
            .AddKeyedScoped<IAIReferenceLinkResolver, ContentItemAILinkGenerator>(AIConstants.DataSourceReferenceTypes.Content)
            .AddScoped<CompositeAIReferenceLinkResolver>()
            .AddScoped<Core.Services.CitationReferenceCollector>()
            .AddScoped<PromptTemplateSelectionService>()
            .AddScoped<IAIToolInstanceAccessor, DefaultAIToolInstanceAccessor>()
            .AddDisplayDriver<AIProfile, AIProfileDisplayDriver>()
            .AddTransient<IConfigureOptions<GeneralAIOptions>, GeneralAIOptionsConfiguration>()
            .AddSignalOptionsChangeTokenSource<GeneralAIOptions>()
            .AddTransient<IConfigureOptions<DefaultAIOptions>, DefaultAIOptionsConfiguration>()
            .AddNavigationProvider<AIProfileAdminMenu>();

        services
            .AddSiteDisplayDriver<GeneralAISettingsDisplayDriver>()
            .AddNavigationProvider<AISiteSettingsAdminMenu>();
        services.AddSiteSettingsPermission(AIConstants.AISettingsGroupId, AIPermissions.ManageAIProfiles);

        services
            .AddAIDeploymentServices()
            .AddPermissionProvider<AIDeploymentPermissionProvider>()
            .AddDisplayDriver<AIDeployment, AIDeploymentDisplayDriver>()
            .AddDisplayDriver<AIDeployment, AIDeploymentModelCapabilitiesDisplayDriver>()
            .AddDisplayDriver<AIDeployment, AIDeploymentPricingDisplayDriver>()
            .AddDisplayDriver<AIDeployment, AIDeploymentCascadedRealtimeDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfileDeploymentDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfileModelParametersDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfileUtilityModelParametersDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplateDeploymentDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplateModelParametersDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplateUtilityModelParametersDisplayDriver>()
            .AddNavigationProvider<AIDeploymentAdminMenu>()
            .AddDataMigration<AIDeploymentTypeMigrations>()
            .AddDataMigration<AIDeploymentV1DocumentMigrations>()
            .AddDataMigration<AIDeploymentPricingMigrations>()
            .AddSiteDisplayDriver<DefaultAIDeploymentSettingsDisplayDriver>()
            .AddSiteDisplayDriver<AIContactMemorySettingsDisplayDriver>();

        // Add tools core functionality.
        services
            .AddDisplayDriver<AIProfile, AIProfileToolsDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfileToolApprovalDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfileAgentsDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfileAgentAccessDisplayDriver>()
            .AddScoped<IAIToolAccessEvaluator, OrchardCoreAIToolAccessEvaluator>()
            .AddPermissionProvider<AIToolPermissionProvider>();

        // Agents the enabled features add: listed unchecked on the Capabilities tab, used only by roles with the
        // agent's permission. CrestApps.Core lists them and gives them every one of their tools when they run; this site's
        // wording tells an agent that a missing tool may be a feature that is turned off.
        services
            .AddPermissionProvider<AIAgentPermissionProvider>()
            .AddScoped<IAICompletionContextBuilderHandler, AIAgentAccessCompletionContextBuilderHandler>();
        services.Configure<AIAgentOptions>(options => options.SharedInstructions = AgentSharedInstructions);

        // Conversations: the system message rendered with the conversation's values, and tool parameters filled
        // from the conversation, on every channel.
        services.AddScoped<IAICompletionContextBuilderHandler, AIConversationLiquidCompletionContextBuilderHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IAIToolParameterContextResolver, AIConversationToolParameterContextResolver>());
        services.TryAddScoped<IAIConversationStartingService, DefaultAIConversationStartingService>();
        services.TryAddScoped<IAIConversationTurnNotifier, AIConversationTurnNotifier>();

        // Quality: scoring conversations, simulated test conversations and the metrics alerts watch.
        services
            .AddScoped<IAIConversationEvaluator, AIConversationEvaluator>()
            .AddScoped<IAIConversationEvaluationStore, YesSqlAIConversationEvaluationStore>()
            .AddScoped<AIConversationEvaluationService>()
            .AddScoped<AIConversationSimulator>()
            .AddScoped<AIConversationMetrics>()
            .AddDataMigration<AIConversationEvaluationIndexMigrations>()
            .AddIndexProvider<AIConversationEvaluationIndexProvider>();

        // Contact memory: a note per contact the profile's instructions get and its conversations rewrite.
        services
            .AddScoped<IAIContactMemoryStore, YesSqlAIContactMemoryStore>()
            .AddScoped<AIContactMemoryService>()
            .AddScoped<IAICompletionContextBuilderHandler, AIContactMemoryCompletionContextBuilderHandler>()
            .AddDataMigration<AIContactMemoryIndexMigrations>()
            .AddIndexProvider<AIContactMemoryIndexProvider>();

        // Speaking styles (tested prompt sections a profile turns on) and guardrails (topics a profile refuses).
        // Their default templates are seeded by a migration as editable System Prompt templates.
        services
            .AddCoreAISpeakingStyles()
            .AddCoreAIGuardrails()
            .AddDisplayDriver<AIProfile, AIProfileSpeakingStyleDisplayDriver>();

        // Profile versions: every save of a profile is kept, numbered, and can be compared and restored.
        services
            .AddCoreAIProfileVersions()
            .AddCoreAIProfileVersionStoresYesSql()
            .AddDisplayDriver<AIProfileVersionEntry, AIProfileVersionEntryDisplayDriver>()
            .AddDataMigration<AIProfileVersionIndexMigrations>();
        services.AddScoped<IOrchestrationContextBuilderHandler, ChatConversationStartingOrchestrationHandler>();

        services.AddDataMigration<AIProfileDefaultContextMigrations>();
        services.AddDataMigration<AIProfileDocumentMigrations>();
        services.AddDataMigration<AILegacyDocumentTypeNameMigrations>();
        services.AddDataMigration<AIProfileV1DocumentMigrations>();

        // Once per tenant, after the profile tables exist: turns on Orchard Core AI Agent on a site upgraded while it used
        // AI tools that now need it.
        services.AddDataMigration<AIAgentUpgradeMigrations>();

        // The ways callers who are not signed in reach a profile, and the warning the editors show when such a profile
        // has tools that are not safe for them.
        services
            .AddAIProfileReachProviders()
            .AddScoped<ICatalogEntryHandler<AIProfile>, AIProfileReachWarningHandler>();

        // AI Profile Template services.
        services
            .AddCoreAIProfileTemplateStoresYesSql()
            .AddDataMigration<AIProfileTemplateIndexMigrations>()
            .AddDataMigration<AISystemPromptTemplateDefaultsMigrations>()
            .AddScoped<DefaultAIProfileTemplateManager>()
            .AddScoped<IAIProfileTemplateManager>(sp => sp.GetRequiredService<DefaultAIProfileTemplateManager>())
            .AddScoped<INamedSourceCatalogManager<AIProfileTemplate>>(sp => sp.GetRequiredService<DefaultAIProfileTemplateManager>())
            .AddScoped<ICatalogEntryHandler<AIProfileTemplate>, AIProfileTemplateHandler>()
            .AddScoped<IAIProfileTemplateProvider, ModuleAIProfileTemplateProvider>()
            .AddScoped<IAIProfileTemplateProvider, AppDataAIProfileTemplateProvider>()
            .AddScoped<AIProfileTemplateProfileFactory>()
            .AddScoped<ProfileScenarioCatalog>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplateDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, SystemPromptTemplateDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplateToolsDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplateAgentsDisplayDriver>()
            .AddNavigationProvider<AITemplateAdminMenu>()
            .AddPermissionProvider<AIProfileTemplatePermissionsProvider>();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes
            .AddGetDeploymentsEndpoint()
            .AddGetConnectionsEndpoint()
            .AddGetVoicesEndpoint();
    }
}

/// <summary>
/// Registers services and configuration for the Indexing feature.
/// </summary>
/// <summary>
/// Registers the deployment provider for cascaded realtime deployments: deployments that answer speech with
/// speech by chaining a speech-to-text, a chat, and a text-to-speech deployment rather than talking to a
/// provider of their own.
/// </summary>
public sealed class CascadedRealtimeStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="CascadedRealtimeStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public CascadedRealtimeStartup(IStringLocalizer<CascadedRealtimeStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        // The deployment carries no connection of its own; it only names the deployments to chain.
        services.AddCoreAIDeploymentProvider(AIConstants.CascadedRealtimeClientName, options =>
        {
            options.DisplayName = S["Cascaded realtime"];
            options.Description = S["Answers speech with speech by chaining a speech-to-text, a chat, and a text-to-speech deployment."];
            options.UseContainedConnection = true;
        });
    }
}

[RequireFeatures(OrchardCoreFeatureIds.Indexing)]
public sealed class IndexingStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDataMigration<IndexProfileEmbeddingMetadataMigrations>();
    }
}

/// <summary>
/// Registers services and configuration for the Recipes feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class RecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddSingleton<IGlobalMethodProvider, AITemplateMethodProvider>();
        services.AddRecipeExecutionStep<AIProfileStep>();
        services.AddRecipeExecutionStep<CreateAIProfileFromTemplateStep>();
        services.AddRecipeExecutionStep<AIProfileTemplateStep>();
        services.AddRecipeExecutionStep<AIDeploymentStep>();
        services.AddRecipeExecutionStep<DeleteAIDeploymentStep>();
    }
}

/// <summary>
/// Registers services and configuration for the Workflows feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AICompletionFromProfileTask, AICompletionFromProfileTaskDisplayDriver>();
        services.AddActivity<AIChatSessionFieldExtractedEvent, AIChatSessionFieldExtractedEventDisplayDriver>();
        services.AddActivity<AIChatSessionAllFieldsExtractedEvent, AIChatSessionAllFieldsExtractedEventDisplayDriver>();
        services.AddActivity<AIChatSessionClosedEvent, AIChatSessionClosedEventDisplayDriver>();
        services.AddActivity<AIChatSessionPostProcessedEvent, AIChatSessionPostProcessedEventDisplayDriver>();

        // AI conversations: workflows that run before a conversation starts, and the tasks they decide with.
        services.AddActivity<AIConversationStartingEvent, AIConversationStartingEventDisplayDriver>();
        services.AddActivity<UseAIProfileTask, UseAIProfileTaskDisplayDriver>();
        services.AddActivity<AIAlertTriggeredEvent, AIAlertTriggeredEventDisplayDriver>();

        services.AddActivity<AIAlertResolvedEvent, AIAlertResolvedEventDisplayDriver>();
        services.AddScoped<AIProfileVersionCopies>();
        services.AddActivity<DeclineConversationTask, DeclineConversationTaskDisplayDriver>();
        services.AddActivity<AIToolCalledEvent, AIToolCalledEventDisplayDriver>();
        services.AddScoped<IAIConversationStartingHandler, WorkflowAIConversationStartingHandler>();
        services.AddActivity<AIConversationTurnEvent, AIConversationTurnEventDisplayDriver>();
        services.AddScoped<IAIConversationTurnHandler, WorkflowAIConversationTurnHandler>();

        // Quality: A/B splits and metric alerts. The tasks that read chat sessions are in ChatWorkflowsStartup.
        services.AddActivity<SplitTrafficTask, SplitTrafficTaskDisplayDriver>();
        services.AddActivity<AIConversationEvaluatedEvent, AIConversationEvaluatedEventDisplayDriver>();
        services.AddActivity<CheckConversationMetricTask, CheckConversationMetricTaskDisplayDriver>();

        // Integrations: signed webhooks to other systems.
        services.AddActivity<SendSignedWebhookTask, SendSignedWebhookTaskDisplayDriver>();
        services.AddActivity<AIGuardrailTriggeredEvent, AIGuardrailTriggeredEventDisplayDriver>();
        services.AddScoped<IAIGuardrailHandler, WorkflowAIGuardrailHandler>();
        // The task posts through the Webhooks building block: one signer, one egress-guarded client.
        services.AddWebhookSender();
    }
}

/// <summary>
/// Registers the <c>Workflow</c> tool instance source: a tool the AI calls that runs a workflow and answers with the
/// workflow's output.
/// </summary>
[Feature(AIConstants.Feature.ToolInstances)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowToolInstancesStartup : StartupBase
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkflowToolInstancesStartup"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public WorkflowToolInstancesStartup(IStringLocalizer<WorkflowToolInstancesStartup> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddAIToolInstanceSource<WorkflowToolInstanceSource>(WorkflowToolConstants.SourceName, entry =>
        {
            entry.DisplayName = S["Workflow"];
            entry.Description = S["Runs a workflow that starts with the 'AI Tool Called' event, and answers with the workflow's output."];
            entry.Category = S["Automation"];

            // A workflow can do anything an activity can, so its tools change data at least and are never open to
            // anyone: a caller needs the instance's permission, signed-in users or the permissions an administrator chose.
            entry.Access = new AIToolInstanceSourceAccess
            {
                MinimumKind = AIToolKind.Write,
                AllowsAnyone = false,
            };
            entry.Parameters = new AIToolInstanceParameterCapabilities
            {
                Bindings =
                [
                    new AIToolParameterBindingOption(WorkflowToolConstants.ArgumentBinding)
                    {
                        DisplayName = S["Workflow argument"],
                        Hint = S["Passed to the workflow as Workflow.Input.Arguments, under the parameter's name."],
                        SupportsTargetName = false,
                    },
                ],
                Hint = S["Declare what the workflow needs. The model fills each one, or you fix it, or it comes from the conversation, such as the customer's number or a conversation variable."],
            };
        });

        services.AddDisplayDriver<AIToolInstance, WorkflowToolInstanceDisplayDriver>();
    }
}

/// <summary>
/// Registers the AI completion with config workflow activity and its feature-contributed display drivers.
/// The activity relies on the Chat Interactions completion context builder to translate its configuration
/// into an AI completion, so it is only available when that feature is enabled.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.AI.Chat.Interactions", OrchardCoreFeatureIds.Workflows)]
public sealed class ChatInteractionsWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AICompletionWithConfigTask, AICompletionWithConfigTaskDisplayDriver>();
        services.AddActivity<AICompletionWithConfigTask, AICompletionWithConfigConnectionDisplayDriver>();
        services.AddActivity<AICompletionWithConfigTask, AICompletionWithConfigParametersDisplayDriver>();
        services.AddActivity<AICompletionWithConfigTask, AICompletionWithConfigToolsDisplayDriver>();
    }
}

/// <summary>
/// Contributes the prompt template selection field to the AI completion with config workflow activity.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.AI.Chat.Interactions", AIPromptingConstants.Feature.Area, OrchardCoreFeatureIds.Workflows)]
public sealed class ChatInteractionsPromptingWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AICompletionWithConfigTask, AICompletionWithConfigPromptSelectionDisplayDriver>();
    }
}

/// <summary>
/// Contributes the AI tool instances field to the AI completion with config workflow activity.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.AI.Chat.Interactions", AIConstants.Feature.ToolInstances, OrchardCoreFeatureIds.Workflows)]
public sealed class ChatInteractionsToolInstancesWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AICompletionWithConfigTask, AICompletionWithConfigToolInstancesDisplayDriver>();
    }
}

/// <summary>
/// Registers services and configuration for the OCDeployments feature.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class OCDeploymentsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<AIProfileDeploymentSource, AIProfileDeploymentStep, AIProfileDeploymentStepDisplayDriver>();
        services.AddDeployment<AIProfileTemplateDeploymentSource, AIProfileTemplateDeploymentStep, AIProfileTemplateDeploymentStepDisplayDriver>();
        services.AddDeployment<AIDeploymentDeploymentSource, AIDeploymentDeploymentStep, AIDeploymentDeploymentStepDisplayDriver>();
        services.AddDeployment<DeleteAIDeploymentDeploymentSource, DeleteAIDeploymentDeploymentStep, DeleteAIDeploymentDeploymentStepDisplayDriver>();
    }
}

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
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBackgroundTask, AIChatSessionCloseBackgroundTask>());

        // Privacy: redacting or stripping ended conversations, and deleting those past the profile's retention.
        services.AddCoreAIConversationPrivacy();
        services.AddScoped<IAIConversationPrivacyHandler, AIConversationEvaluationPrivacyHandler>();
        services.AddScoped<IAIConversationPrivacyHandler, AISiteNamePrivacyHandler>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IBackgroundTask, AIConversationPrivacyBackgroundTask>());

        services.AddDisplayDriver<AIProfile, AIProfileResponseHandlerDisplayDriver>();

        // Register the AI chat session prompt store.
        services
            .AddDataMigration<AIChatSessionPromptIndexMigrations>()
            .AddDataMigration<AIChatSessionPromptDataMigrations>()
            .AddDataMigration<AIChatSessionV1PromptDataMigrations>();

        services.AddCoreAIChatSessionProcessing();

        // OC uses IBackgroundTask with distributed locking instead of IHostedService,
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

/// <summary>
/// Registers services and configuration for the ChatWorkflows feature.
/// </summary>
[RequireFeatures(AIConstants.Feature.ChatCore, OrchardCoreFeatureIds.Workflows)]
public sealed class ChatWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAIChatSessionHandler, DataExtractionChatSessionHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAIChatSessionHandler, ConversationTurnChatSessionHandler>());
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IAIChatSessionHandler, PostSessionProcessingChatSessionHandler>());

        // These activities and services read or change chat sessions, so they need the chat session manager and
        // prompt store that only the ChatCore feature registers. A tenant with Workflows and AI but no chat cannot
        // build them, and the workflow editor, which creates every activity, fails on that tenant.
        services.AddActivity<SetConversationVariablesTask, SetConversationVariablesTaskDisplayDriver>();

        // Conversation flows: stage-by-stage guidance built from workflow activities.
        services.AddActivity<AIConversationFlowStartedEvent, AIConversationFlowStartedEventDisplayDriver>();
        services.AddActivity<AIConversationStageTask, AIConversationStageTaskDisplayDriver>();
        services.AddScoped<AIConversationFlows>();
        services.AddScoped<IAICompletionContextBuilderHandler, AIConversationFlowCompletionHandler>();
        services.AddScoped<IToolRegistryProvider, AIConversationFlowToolProvider>();
        services.AddDisplayDriver<AIProfile, AIProfileFlowDisplayDriver>();

        // Quality and memory: QA evaluations, simulated tests, analysis reruns and contact memory.
        services.AddActivity<EvaluateConversationTask, EvaluateConversationTaskDisplayDriver>();
        services.AddActivity<SimulateConversationTask, SimulateConversationTaskDisplayDriver>();
        services.AddActivity<RerunConversationAnalysisTask, RerunConversationAnalysisTaskDisplayDriver>();
        services.AddActivity<UpdateContactMemoryTask, UpdateContactMemoryTaskDisplayDriver>();
    }
}

/// <summary>
/// Registers services and configuration for the ApiChat feature.
/// </summary>
[Feature(AIConstants.Feature.ChatApi)]
public sealed class ApiChatStartup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    /// <summary>
    /// Initializes a new instance of the <see cref="ApiChatStartup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The shell configuration.</param>
    public ApiChatStartup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        // Every API key, and every signed-in API caller, gets a quota of model calls on the completion routes; an
        // operator changes it under CrestApps_Throttling:AttemptPolicies:ai-api-completions.
        services
            .AddAttemptPolicy(AICompletionQuotaFilter.PolicyName, AICompletionQuotaFilter.DefaultPermitLimit, AICompletionQuotaFilter.DefaultWindow)
            .AddAttemptPolicyOverrides(_shellConfiguration.GetSection(CrestApps.OrchardCore.Throttling.AttemptLimitOptions.SectionName));
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes
            .AddApiAIChatSessionEndpoint()
            .AddApiAIUtilityCompletionEndpoint<ApiChatStartup>()
            .AddApiAICompletionEndpoint<ApiChatStartup>()
            .MapAIConversationsApi();
    }
}

/// <summary>
/// Registers services and configuration for the ConnectionManagement feature.
/// </summary>
[Feature(AIConstants.Feature.ConnectionManagement)]
public sealed class ConnectionManagementStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<ICatalogEntryHandler<AIProviderConnection>, AIProviderConnectionHandler>();
        services.AddScoped<ICatalogEntryHandler<AIProviderConnection>, ImportedCredentialHandler<AIProviderConnection>>();

        services.AddDisplayDriver<AIProviderConnection, AIProviderConnectionDisplayDriver>();
        services.AddNavigationProvider<AIConnectionsAdminMenu>();
        services.AddPermissionProvider<AIConnectionPermissionsProvider>();
    }
}

/// <summary>
/// Registers services and configuration for the ConnectionManagementRecipes feature.
/// </summary>
[Feature(AIConstants.Feature.ConnectionManagement)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class ConnectionManagementRecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<AIProviderConnectionsStep>();
    }
}

/// <summary>
/// Registers services and configuration for the ConnectionManagementOCDeployments feature.
/// </summary>
[Feature(AIConstants.Feature.ConnectionManagement)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class ConnectionManagementOCDeploymentsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<AIProviderConnectionDeploymentSource, AIProviderConnectionDeploymentStep, AIProviderConnectionDeploymentStepDisplayDriver>();
    }
}

/// <summary>
/// Registers services and configuration for the ChatAnalytics feature.
/// </summary>
[Feature(AIConstants.Feature.ChatAnalytics)]
public sealed class ChatAnalyticsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddDataMigration<AIChatSessionMetricsIndexMigrations>()
            .AddDataMigration<AICompletionUsageIndexMigrations>()
            .AddIndexProvider<AICompletionUsageIndexProvider>()
            .AddDataMigration<AIVoiceSessionSummaryIndexMigrations>()
            .AddIndexProvider<AIVoiceSessionSummaryIndexProvider>();

        // The table is this feature's, so the store that fills it is too. Without it the tenant keeps the default
        // that records nothing, and the voice loop's summaries are dropped rather than written to a missing table.
        services.Replace(ServiceDescriptor.Scoped<IAIVoiceSessionSummaryStore, YesSqlAIVoiceSessionSummaryStore>());
    }
}

/// <summary>
/// Registers services and configuration for the ToolInstances feature.
/// </summary>
[Feature(AIConstants.Feature.ToolInstances)]
public sealed class ToolInstancesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        // Tool-instance access is enforced when a profile, template, or chat interaction is configured, so
        // the default registry is used to surface the instances stored on the completion context at chat time
        // without re-checking permissions during the AI session.
        services.AddCrestAppsCore(crestApps => crestApps
            .AddAISuite(ai => ai
                .AddToolInstances(toolInstances => toolInstances
                    .AddHttpApiRequestSource()
                    .AddDocumentationSearchSources()
                    .AddYesSqlStores()
                )
            )
        );

        // The HTTP API Request tool and the documentation sources call addresses a tenant user types, so their clients
        // refuse the site's own network at connect, redirects included.
        services.AddAIEgressGuards();

        services.TryAddEnumerable(
        [
            ServiceDescriptor.Transient<IAIToolInstanceHandler, AlgoliaDocumentationToolInstanceExportHandler>(),
            ServiceDescriptor.Transient<IAIToolInstanceHandler, HttpApiRequestToolInstanceExportHandler>(),
        ]);

        // Has to follow AddToolInstances: it corrects the credentials after CrestApps.Core's handler merged a recipe.
        services.AddScoped<ICatalogEntryHandler<AIToolInstance>, AIToolInstanceCredentialHandler>();

        services
            .AddDataMigration<AIToolInstanceIndexMigrations>()
            .AddScoped<ICatalogEntryHandler<AIToolInstance>, ImportedCredentialHandler<AIToolInstance>>()
            .AddDisplayDriver<AIToolInstance, AIToolInstanceDisplayDriver>()
            .AddDisplayDriver<AIToolInstance, HttpApiRequestToolInstanceDisplayDriver>()
            .AddDisplayDriver<AIToolInstance, SitemapDocumentationToolInstanceDisplayDriver>()
            .AddDisplayDriver<AIToolInstance, SearchIndexDocumentationToolInstanceDisplayDriver>()
            .AddDisplayDriver<AIToolInstance, AlgoliaDocumentationToolInstanceDisplayDriver>()
            .AddDisplayDriver<AIToolInstance, WebsiteSearchToolInstanceDisplayDriver>()
            // Has to follow the HTTP API request editor, which removes the secret parameters of a tool that moves.
            .AddDisplayDriver<AIToolInstance, AIToolInstanceParametersDisplayDriver>()
            .AddDisplayDriver<AIToolInstance, AIToolInstanceAccessDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfileToolInstancesDisplayDriver>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplateToolInstancesDisplayDriver>()
            .AddNavigationProvider<AIToolInstanceAdminMenu>()
            .AddPermissionProvider<AIToolInstancePermissionsProvider>();
    }
}

/// <summary>
/// Registers the recipe execution step for the ToolInstances feature.
/// </summary>
[Feature(AIConstants.Feature.ToolInstances)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class ToolInstancesRecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<AIToolInstanceStep>();
    }
}

/// <summary>
/// Registers the deployment step for the ToolInstances feature.
/// </summary>
[Feature(AIConstants.Feature.ToolInstances)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class ToolInstancesOCDeploymentsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<AIToolInstanceDeploymentSource, AIToolInstanceDeploymentStep, AIToolInstanceDeploymentStepDisplayDriver>();
    }
}

/// <summary>
/// Registers services and configuration for the Personas feature.
/// </summary>
[Feature(AIConstants.Feature.Personas)]
public sealed class PersonasStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddCrestAppsCore(crestApps => crestApps
            .AddAISuite(ai => ai
                .AddPersonas(personas => personas
                    .AddYesSqlStores()
                )
            )
        );

        services
            .AddDataMigration<AIPersonaIndexMigrations>()
            .AddScoped<ICatalogEntryHandler<AIPersona>, AIPersonaDeletionHandler>()
            .AddDisplayDriver<AIPersona, AIPersonaDisplayDriver>()
            .AddDisplayDriver<AIProfile, AIProfilePersonaDisplayDriver>()
            .AddScoped<IAIConversationPrivacyHandler, AIPersonaNamePrivacyHandler>()
            .AddDisplayDriver<AIProfileTemplate, AIProfileTemplatePersonaDisplayDriver>()
            .AddNavigationProvider<AIPersonaAdminMenu>()
            .AddPermissionProvider<AIPersonaPermissionsProvider>();
    }
}

/// <summary>
/// Registers the recipe execution step for the Personas feature.
/// </summary>
[Feature(AIConstants.Feature.Personas)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class PersonasRecipesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<AIPersonaStep>();
    }
}

/// <summary>
/// Registers the deployment step for the Personas feature.
/// </summary>
[Feature(AIConstants.Feature.Personas)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class PersonasOCDeploymentsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<AIPersonaDeploymentSource, AIPersonaDeploymentStep, AIPersonaDeploymentStepDisplayDriver>();
    }
}

/// <summary>
/// Adds the persona picker to the "AI completion with configuration" workflow task.
/// </summary>
[RequireFeatures("CrestApps.OrchardCore.AI.Chat.Interactions", AIConstants.Feature.Personas, OrchardCoreFeatureIds.Workflows)]
public sealed class ChatInteractionsPersonasWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AICompletionWithConfigTask, AICompletionWithConfigPersonaDisplayDriver>();
    }
}

/// <summary>
/// Holds each chat API caller to a generous number of calls a minute to the chat completion and AG-UI endpoints, when
/// Orchard Core's Rate Limits feature is enabled. The limiter runs before the endpoint's own authentication, so a client
/// that sends an API key or an access token is counted by its IP address; a signed-in browser user is counted by user.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.RateLimits)]
public sealed class ChatApiRateLimitsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<RateLimitsOptions>(options => options.AddClientGroupRateLimit(
            AIConstants.RateLimitGroups.ChatApi,
            AIConstants.RateLimitGroups.RequestsPerMinute,
            TimeSpan.FromMinutes(1))
            .AddJsonRejectionHandler("CompleteAIChat", "CompleteAIUtility"));
    }
}

/// <summary>
/// Registers the driver that remembers what a profile does first, before every other driver of the profile, so the
/// check that runs last can tell whether the editors changed it.
/// </summary>
public sealed class ProfileRoleReachSnapshotStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => int.MinValue / 2;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDisplayDriver<AIProfile, AIProfileWorkflowWorkSnapshotDisplayDriver>();
}

/// <summary>
/// Registers last the driver that refuses a change of what a profile does while work that runs as a role the editor may
/// not choose reaches it: workflow AI tasks, and the post-session tasks that are offered always-available agents.
/// </summary>
public sealed class ProfileRoleReachCheckStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => int.MaxValue / 2;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
        => services.AddDisplayDriver<AIProfile, AIProfileWorkflowWorkCheckDisplayDriver>();
}

/// <summary>
/// Registers the drivers that remember a workflow AI task's settings first, before every other driver of the task.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowToolIdentitySnapshotStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => int.MinValue / 2;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AICompletionFromProfileTask, AIWorkflowTaskWorkSnapshotDisplayDriver<AICompletionFromProfileTask>>();
    }
}

/// <summary>
/// Registers the "Run AI tools as" editor of the profile task last, so it sees every change the other drivers made.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class WorkflowToolIdentityEditorStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => int.MaxValue / 2;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AICompletionFromProfileTask, AICompletionFromProfileToolIdentityDisplayDriver>();
    }
}

/// <summary>
/// Registers the driver that remembers the direct-config task's settings first.
/// </summary>
[RequireFeatures(AIConstants.Feature.ChatInteractions, OrchardCoreFeatureIds.Workflows)]
public sealed class ChatInteractionsWorkflowToolIdentitySnapshotStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => int.MinValue / 2;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AICompletionWithConfigTask, AIWorkflowTaskWorkSnapshotDisplayDriver<AICompletionWithConfigTask>>();
    }
}

/// <summary>
/// Registers the "Run AI tools as" editor of the direct-config task last, after the drivers other modules add to it.
/// </summary>
[RequireFeatures(AIConstants.Feature.ChatInteractions, OrchardCoreFeatureIds.Workflows)]
public sealed class ChatInteractionsWorkflowToolIdentityEditorStartup : StartupBase
{
    /// <inheritdoc/>
    public override int Order => int.MaxValue / 2;

    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<AICompletionWithConfigTask, AICompletionWithConfigToolIdentityDisplayDriver>();
    }
}
