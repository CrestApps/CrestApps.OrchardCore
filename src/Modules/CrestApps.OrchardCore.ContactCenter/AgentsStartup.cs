using CrestApps.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Services.Retention;
using CrestApps.OrchardCore.ContactCenter.Deployments.Sources;
using CrestApps.OrchardCore.ContactCenter.Deployments.Steps;
using CrestApps.OrchardCore.ContactCenter.Drivers;
using CrestApps.OrchardCore.ContactCenter.Handlers;
using CrestApps.OrchardCore.ContactCenter.Indexes;
using CrestApps.OrchardCore.ContactCenter.Jobs;
using CrestApps.OrchardCore.ContactCenter.Migrations;
using CrestApps.OrchardCore.ContactCenter.Recipes;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.ContactCenter.Workflows.Drivers;
using CrestApps.OrchardCore.ContactCenter.Workflows.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.ContactCenter;

/// <summary>
/// Registers the Contact Center Agents feature: agent profiles, skills, and state reason codes together with
/// their administration screens, and the durable agent presence, availability sessions, heartbeat recovery, and
/// logout synchronization that track who is working.
/// </summary>
[Feature(ContactCenterConstants.Feature.Agents)]
public sealed class AgentsStartup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    /// <summary>
    /// Initializes a new instance of the <see cref="AgentsStartup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The shell configuration used to bind availability policy.</param>
    public AgentsStartup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        // The agent-profile directory (store, manager, index) is provided by the Agent Services feature this
        // feature depends on, so it is not registered again here.
        services
            .AddScoped<IAgentStateReasonCodeStore, AgentStateReasonCodeStore>()
            .AddScoped<IAgentStateReasonCodeManager, AgentStateReasonCodeManager>();

        // Agents are named in reports by their profile's user name, which a profile made on first sign-in did not
        // carry. This feature depends on Users, so it is where the name can be read from the account.
        services
            .AddScoped<ICatalogEntryHandler<AgentProfile>, AgentProfileUserNameHandler>()
            .AddScoped<IModularTenantEvents, AgentProfileUserNameBackfill>();

        services
            .AddIndexProvider<AgentQueueMembershipIndexProvider>()
            .AddDataMigration<AgentQueueMembershipIndexMigrations>()
            .AddIndexProvider<AgentAllowedQueueIndexProvider>()
            .AddDataMigration<AgentAllowedQueueIndexMigrations>();

        services
            .AddScoped<ICatalogEntryHandler<AgentStateReasonCode>, AgentStateReasonCodeHandler>()
            .AddIndexProvider<AgentStateReasonCodeIndexProvider>()
            .AddDataMigration<AgentStateReasonCodeIndexMigrations>();

        // Agent administration screens.
        services.AddDisplayDriver<AgentStateReasonCode, AgentStateReasonCodeDisplayDriver>();
        services.AddNavigationProvider<ContactCenterAgentsAdminMenu>();

        // Durable agent presence, availability sessions, heartbeat recovery, and logout synchronization.
        services
            .AddOptions<AgentAvailabilityOptions>()
            .Bind(_shellConfiguration.GetSection("CrestApps:ContactCenter:Availability"))
            .Validate(options => options.HeartbeatTimeout > TimeSpan.Zero, "HeartbeatTimeout must be greater than zero.")
            .Validate(options => options.MaximumWrapUpDuration > TimeSpan.Zero, "MaximumWrapUpDuration must be greater than zero.")
            .ValidateOnStart();

        services
            .AddScoped<IAgentStateTransitionService, AgentStateTransitionService>()
            .AddScoped<IAgentPresenceManager, AgentPresenceManagerService>()
            .AddScoped<IActivityDispositionHandler, ContactCenterActivityDispositionHandler>()
            // Every completion with a disposition is published, so a workflow can follow up on it.
            .AddScoped<IActivityDispositionHandler, ActivityDispositionAppliedPublisher>()
            // A subject action's follow-up can go to the agent the call was placed or connected for.
            .AddScoped<IActivityCallAgentResolver, InteractionActivityCallAgentResolver>()
            .AddScoped<IAgentSessionStore, AgentSessionStore>()
            .AddScoped<IAgentSessionManager, AgentSessionManager>()
            .AddScoped<IAgentSessionService, AgentSessionService>()
            .AddScoped<IAgentAvailabilityService, AgentAvailabilityService>()
            // Whether an agent has a phone open: the agent's screens warn with it and routing passes over an agent
            // without one, so a call is never handed to someone it cannot ring.
            .AddScoped<IAgentPhoneStatusService, AgentPhoneStatusService>()
            .AddScoped<IAgentAvailabilityRecoveryService, AgentAvailabilityRecoveryService>()
            .AddScoped<IContactCenterRetentionPolicy, AgentSessionRetentionPolicy>();

        services
            .AddIndexProvider<AgentSessionIndexProvider>()
            .AddDataMigration<AgentSessionIndexMigrations>();

        // Callers wait on these jobs, so they go on two minutes after the server of a run stopped.
        services.AddFastJobRecovery();
        services.AddJob<AgentSessionCleanupJob>(AgentSessionCleanupJob.Name, AgentSessionCleanupJob.Describe)
            .ReplaceBackgroundTask(AgentSessionCleanupJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.AgentSessionCleanupBackgroundTask");
        services.AddJob<AgentAvailabilityRecoveryJob>(AgentAvailabilityRecoveryJob.Name, AgentAvailabilityRecoveryJob.Describe)
            .ReplaceBackgroundTask(AgentAvailabilityRecoveryJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.AgentAvailabilityRecoveryBackgroundTask");

        services.ConfigureOptions<ContactCenterAgentSignOutCookieConfiguration>();
    }
}

/// <summary>
/// Registers the deployment steps that export the agent configuration owned by the agents feature.
/// </summary>
[Feature(ContactCenterConstants.Feature.Agents)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class AgentsDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<AgentStateReasonCodeDeploymentSource, AgentStateReasonCodeDeploymentStep>();
    }
}

/// <summary>
/// Registers the recipe steps that import the agent configuration owned by the agents feature.
/// </summary>
[Feature(ContactCenterConstants.Feature.Agents)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class AgentsRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<AgentStateReasonCodeStep>();
    }
}

/// <summary>
/// Registers the Set Agent Presence workflow task, available only when both Orchard Core Workflows and the
/// Agents feature are enabled so the required presence service is always resolvable.
/// </summary>
[Feature(ContactCenterConstants.Feature.Agents)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class ContactCenterAvailabilityWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<SetAgentPresenceTask, SetAgentPresenceTaskDisplayDriver>();
    }
}
