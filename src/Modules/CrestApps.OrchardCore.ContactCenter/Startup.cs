using CrestApps.Core.Services;
using CrestApps.OrchardCore.Configuration;
using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.HealthChecks;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Services.Retention;
using CrestApps.OrchardCore.ContactCenter.Deployments.Drivers;
using CrestApps.OrchardCore.ContactCenter.Drivers;
using CrestApps.OrchardCore.ContactCenter.Endpoints;
using CrestApps.OrchardCore.ContactCenter.Handlers;
using CrestApps.OrchardCore.ContactCenter.Indexes;
using CrestApps.OrchardCore.ContactCenter.Jobs;
using CrestApps.OrchardCore.ContactCenter.Migrations;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.ContactCenter.Workflows.Drivers;
using CrestApps.OrchardCore.ContactCenter.Workflows.Models;
using CrestApps.OrchardCore.ContactCenter.Workflows.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Telephony.Core.Services;
using CrestApps.OrchardCore.Webhooks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;
using OrchardCore.Workflows.Helpers;
using OrchardCore.Workflows.Services;

namespace CrestApps.OrchardCore.ContactCenter;

/// <summary>
/// Registers the services and configuration for the base Contact Center feature.
/// </summary>
public sealed class Startup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    /// <summary>
    /// Initializes a new instance of the <see cref="Startup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The shell configuration used to bind Contact Center options.</param>
    public Startup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(ContactCenterStorage.CollectionName));

        services.ValidateTenantOptionsOnActivation();

        services
            .AddOptions<ContactCenterRetentionOptions>()
            .Bind(_shellConfiguration.GetSection("CrestApps:ContactCenter:Retention"))
            .Validate(
                options => options.InteractionEventRetentionDays >= 0,
                "'CrestApps:ContactCenter:Retention:InteractionEventRetentionDays' cannot be negative. Use zero to keep interaction events indefinitely.")
            .Validate(
                options => options.ProjectionReplayHorizonDays >= 0,
                "'CrestApps:ContactCenter:Retention:ProjectionReplayHorizonDays' cannot be negative. Use zero to apply no replay floor.")
            .Validate(
                options => options.LegalHoldMinimumDays >= 0,
                "'CrestApps:ContactCenter:Retention:LegalHoldMinimumDays' cannot be negative. Use zero to apply no legal-hold floor.")
            .Validate(
                options => options.InteractionRetentionDays >= 0
                    && options.CallSessionRetentionDays >= 0
                    && options.QueueItemRetentionDays >= 0
                    && options.ActivityReservationRetentionDays >= 0
                    && options.OutboxMessageRetentionDays >= 0
                    && options.WebhookInboxMessageRetentionDays >= 0
                    && options.ProviderCommandRetentionDays >= 0
                    && options.AgentSessionRetentionDays >= 0
                    && options.CallbackRequestRetentionDays >= 0
                    && options.SharedVoicemailRetentionDays >= 0
                    && options.EventMetricRetentionDays >= 0
                    && options.CallQualityRecordRetentionDays >= 0
                    && options.DialerPacingCycleRetentionDays >= 0
                    && options.SecureCaptureRetentionDays >= 0
                    && options.ProcessedEventRetentionDays >= 0
                    && options.WorkStateRetentionDays >= 0,
                "Every 'CrestApps:ContactCenter:Retention' window must be zero or greater. Use zero to keep that entity indefinitely.")
            .Validate(
                options => options.ProcessedEventDeliveryEnvelopeDays >= 0,
                "'CrestApps:ContactCenter:Retention:ProcessedEventDeliveryEnvelopeDays' cannot be negative. Use zero to apply no redelivery floor.")
            .Validate(
                options => options.PurgeBatchSize >= 0,
                "'CrestApps:ContactCenter:Retention:PurgeBatchSize' cannot be negative. Use zero to apply the default batch size.")
            .Validate(
                options => options.MaxPurgeBatchesPerCycle >= 0,
                "'CrestApps:ContactCenter:Retention:MaxPurgeBatchesPerCycle' cannot be negative. Use zero to apply the default batch budget.")
            .ValidateOnStart();

        services
            .AddOptions<ContactCenterCoordinationOptions>()
            .Bind(_shellConfiguration.GetSection("CrestApps:ContactCenter:Coordination"))
            .Validate(
                options => options.InboundLockTimeout > TimeSpan.Zero,
                "'CrestApps:ContactCenter:Coordination:InboundLockTimeout' must be greater than zero.")
            .Validate(
                options => options.InboundLockExpiration > TimeSpan.Zero,
                "'CrestApps:ContactCenter:Coordination:InboundLockExpiration' must be greater than zero.")
            .ValidateOnStart();

        // Every coordination timing is validated in one place so a value that would never acquire a lock, or
        // would let a second node take work the first is still doing, fails at startup naming the key.
        services.AddSingleton<IValidateOptions<ContactCenterCoordinationOptions>, ContactCenterCoordinationOptionsValidator>();

        services
            .AddOptions<ContactCenterTopologyOptions>()
            .Bind(_shellConfiguration.GetSection("CrestApps:ContactCenter:Topology"))
            .Validate(
                options => string.IsNullOrWhiteSpace(options.ProfileId)
                    || ContactCenterTopologyProfiles.Find(options.ProfileId) is not null,
                $"'CrestApps:ContactCenter:Topology:ProfileId' is not recognized. Recognized profiles are: {string.Join(", ", ContactCenterTopologyProfiles.All.Select(profile => profile.Id).Order(StringComparer.Ordinal))}.")
            .ValidateOnStart();

        services.AddSingleton<ContactCenterTopologyState>();
        services.AddScoped<IModularTenantEvents, ContactCenterTopologyValidator>();

        // Defaults for the contracts optional features implement. They are registered here, in the feature that
        // declares them, so every consumer can take the contract as a plain constructor parameter instead of
        // scanning the container for it; the owning feature replaces its own. TryAdd plus Replace is order-safe,
        // which a bare AddScoped in both places would not be.
        services.TryAddScoped<ICallbackService, NoCallbackService>();
        services.TryAddScoped<IAgentWorkStateHealingService, NoAgentWorkStateHealingService>();
        services.TryAddScoped<IQueuedVoiceWorkOfferService, NoQueuedVoiceWorkOfferService>();
        services.TryAddScoped<IDialerProfileReader, NullDialerProfileReader>();

        // The entry-point chain asks every registered resolver in turn. It lives here rather than in the
        // inbound feature because the inbound processor is constructed on tenants that have no resolvers at
        // all, and a chain over nothing is a valid chain that resolves nothing.
        services.TryAddScoped<EntryPointResolverChain>();

        services.TryAddScoped<IProviderCallStateSynchronizationService, NoProviderCallStateSynchronizationService>();

        // Healing declares its synchronization dependency but resolves it lazily, because presence constructs
        // healing and synchronization ends up back at presence.
        services.TryAddScoped(sp => new Lazy<IProviderCallStateSynchronizationService>(sp.GetRequiredService<IProviderCallStateSynchronizationService>));
        services
            .AddOptions<ContactCenterFeatureLifecycleOptions>()
            .Bind(_shellConfiguration.GetSection("CrestApps:ContactCenter:FeatureLifecycle"))
            .Validate(
                options => options.DrainTimeoutSeconds is >= 1 and <= 300,
                "The Contact Center feature drain timeout must be between 1 and 300 seconds.")
            .Validate(
                options => options.ShutdownDrainTimeoutSeconds is >= 0 and <= 60,
                "The Contact Center shutdown drain timeout must be between 0 and 60 seconds.")
            .ValidateOnStart();

        // A node that is shutting down stops offering, assigning and dialing the moment the host says so, so it
        // does not start routing work it will not be alive to finish. A singleton, so the registration on the host's
        // stopping token goes with the shell; activation is what makes the registration.
        services.AddSingleton<ContactCenterShutdownDrain>();
        services.AddScoped<IModularTenantEvents>(sp => sp.GetRequiredService<ContactCenterShutdownDrain>());

        services
            .AddScoped<ContactCenterFeatureLifecycleCoordinator>()
            .AddScoped<IFeatureEventHandler, ContactCenterFeatureLifecycleHandler>()
            .AddSingleton<IContactCenterFeatureWorkManager, ContactCenterFeatureWorkManager>()
            .AddScoped<IProviderWebhookInboxDispatchGate, VoiceProviderWebhookInboxDispatchGate>()
            .AddScoped<IContactCenterFeatureLifecycleParticipant>(serviceProvider =>
                new ContactCenterFeatureWorkLifecycleParticipant(
                    ContactCenterConstants.Feature.Area,
                    serviceProvider.GetRequiredService<IContactCenterFeatureWorkManager>(),
                    serviceProvider.GetRequiredService<IOptions<ContactCenterFeatureLifecycleOptions>>()))
            .AddScoped<IInteractionStore, InteractionStore>()
            .AddScoped<IInteractionManager, InteractionManager>()
            .AddScoped<IInteractionEventStore, InteractionEventStore>()
            .AddScoped<IInteractionEventUpcastService, DefaultInteractionEventUpcastService>()
            .AddScoped<IContactCenterOutboxStore, ContactCenterOutboxStore>()
            .AddScoped<IContactCenterOutbox, ContactCenterOutbox>()
            .AddScoped<IContactCenterScopeExecutor, ContactCenterScopeExecutor>()
            .AddScoped<IContactCenterWorkStateActivityProjection, ContactCenterWorkStateActivityProjection>()
            .AddScoped<IContactCenterActivityWriter, ContactCenterActivityWriter>()
            .AddScoped<ContactCenterEventDispatchContext>()
            .AddScoped<IContactCenterEventPublisher, DefaultContactCenterEventPublisher>()
            .AddScoped<IContactCenterAuditRecorder, ContactCenterAuditRecorder>()

            // For the services an event handler depends on: the recorder needs the publisher, the publisher's
            // outbox needs every handler, so injecting the recorder itself there would close a construction cycle.
            .AddScoped(serviceProvider => new Lazy<IContactCenterAuditRecorder>(serviceProvider.GetRequiredService<IContactCenterAuditRecorder>))
            .AddScoped<IContactCenterMetricStore, ContactCenterMetricStore>()
            .AddScoped<IContactCenterMetricDeltaStore, ContactCenterMetricDeltaStore>()
            .AddScoped<IContactCenterMetricRollupService, ContactCenterMetricRollupService>()
            .AddScoped<IContactCenterMetricsService, ContactCenterMetricsService>()
            .AddScoped<IContactCenterProjectionCheckpointStore, ContactCenterProjectionCheckpointStore>()
            .AddScoped<IContactCenterMetricsProjectionMaintenanceService, ContactCenterMetricsProjectionMaintenanceService>()
            .AddScoped<IContactCenterEventDeduplicationService, ContactCenterEventDeduplicationService>()
            .AddScoped<IContactCenterEventHandler, ContactCenterMetricsProjectionHandler>()
            .AddScoped<IContactCenterProcessedEventStore, ContactCenterProcessedEventStore>()
            .AddScoped<IContactCenterRetentionService, ContactCenterRetentionService>()
            .AddScoped<IContactCenterRetentionPolicy, InteractionEventRetentionPolicy>()
            .AddScoped<IContactCenterRetentionPolicy, InteractionRetentionPolicy>()
            .AddScoped<IContactCenterRetentionPolicy, CallSessionRetentionPolicy>()
            .AddScoped<IContactCenterRetentionPolicy, ContactCenterOutboxMessageRetentionPolicy>()
            .AddScoped<IContactCenterRetentionPolicy, ContactCenterEventMetricRetentionPolicy>()
            .AddScoped<IContactCenterRetentionPolicy, ContactCenterEventMetricDeltaRetentionPolicy>()
            .AddScoped<IContactCenterRetentionPolicy, ContactCenterProcessedEventRetentionPolicy>()
            .AddScoped<IContactCenterAssistService, ContactCenterAssistService>()
            .AddScoped<ICatalogEntryHandler<Interaction>, InteractionHandler>();

        // The reusable voice media library (hold music, greetings, prompts) referenced by queues, campaigns, and
        // entry points. Registered in the base feature so the library is available wherever those are configured.
        // The provisioning service keeps each clip's master copy and gives a provider its copy on first use; the
        // availability cache is per tenant and spares the provider a question before every play.
        services
            .AddScoped<IVoiceMediaItemStore, VoiceMediaItemStore>()
            .AddScoped<IVoiceMediaItemManager, VoiceMediaItemManager>()
            .AddScoped<IVoiceMediaProvisioningService, VoiceMediaProvisioningService>()
            .AddSingleton<IVoiceMediaAvailabilityCache, VoiceMediaAvailabilityCache>()
            .AddSingleton<IVoiceMediaUploadCoordinator, VoiceMediaUploadCoordinator>()
            .AddScoped<IVoiceMediaCopyRecorder, DeferredVoiceMediaCopyRecorder>()
            .AddScoped<ICatalogEntryHandler<VoiceMediaItem>, VoiceMediaItemHandler>()
            .AddDisplayDriver<VoiceMediaItem, VoiceMediaItemDisplayDriver>()
            .AddIndexProvider<VoiceMediaItemIndexProvider>()
            .AddDataMigration<VoiceMediaItemIndexMigrations>();

        services.AddNavigationProvider<ContactCenterVoiceMediaAdminMenu>();

        services
            .AddIndexProvider<ContactCenterEventMetricIndexProvider>()
            .AddDataMigration<ContactCenterEventMetricIndexMigrations>()
            .AddIndexProvider<ContactCenterEventMetricDeltaIndexProvider>()
            .AddDataMigration<ContactCenterEventMetricDeltaIndexMigrations>()
            .AddIndexProvider<AgentDailyTimeSummaryIndexProvider>()
            .AddDataMigration<AgentDailyTimeSummaryIndexMigrations>();

        services
            .AddIndexProvider<ContactCenterProcessedEventIndexProvider>()
            .AddDataMigration<ContactCenterProcessedEventIndexMigrations>();

        services
            .AddIndexProvider<ContactCenterProjectionCheckpointIndexProvider>()
            .AddDataMigration<ContactCenterProjectionCheckpointIndexMigrations>();

        services
            .AddScoped<ICallSessionStore, CallSessionStore>()
            .AddScoped<ICallSessionManager, CallSessionManager>()
            .AddScoped<ICallSessionUpdater, ScopedCallSessionUpdater>();

        services
            .AddIndexProvider<InteractionIndexProvider>()
            .AddDataMigration<InteractionIndexMigrations>();

        services
            .AddIndexProvider<InteractionEventIndexProvider>()
            .AddDataMigration<InteractionEventIndexMigrations>();

        // The dialer decision log: routing decisions and dial suppressions indexed by queue, campaign, record, agent,
        // outcome and reason as they are written, with the decisions written before the log existed indexed once by a
        // job.
        services
            .AddScoped<IDialerDecisionLog, DialerDecisionLog>()
            .AddIndexProvider<DialerDecisionIndexProvider>()
            .AddDataMigration<DialerDecisionIndexMigrations>();

        services
            .AddIndexProvider<ContactCenterOutboxMessageIndexProvider>()
            .AddDataMigration<ContactCenterOutboxMessageIndexMigrations>();

        // Routing owns assignment and reservation state in its own document so that a routing transition never
        // contends with a CRM edit of the same activity row. The work state itself is a Contact Center document;
        // the base feature composes Omnichannel Management so its CRM activity projection and administration
        // surfaces are available together.
        services
            .AddScoped<IContactCenterWorkStateStore, ContactCenterWorkStateStore>()
            .AddScoped<IContactCenterRetentionPolicy, ContactCenterWorkStateRetentionPolicy>()
            .AddScoped<IContactCenterWorkStateManager, ContactCenterWorkStateManager>()
            .AddScoped<IContactCenterWorkStateService, ContactCenterWorkStateService>()
            .AddScoped<IAuthorizationHandler, ContactCenterActivityOwnershipAuthorizationHandler>()
            .AddScoped<IActivityOfferKeepAlive, PreviewOfferKeepAlive>()
            .AddIndexProvider<ContactCenterWorkStateIndexProvider>()
            .AddDataMigration<ContactCenterWorkStateIndexMigrations>();

        // The call-session index and its migration canonicalize provider identity, and this feature does not
        // depend on Telephony, so the resolver must also be available without the Telephony module.
        services.AddProviderIdentityResolver();

        services
            .AddIndexProvider<CallSessionIndexProvider>()
            .AddDataMigration<CallSessionIndexMigrations>()
            .AddIndexProvider<CallSessionLegIndexProvider>()
            .AddDataMigration<CallSessionLegIndexMigrations>();

        // Call quality records are written only by Voice, and read by the reports, which do not depend on it.
        services
            .AddScoped<ICallQualityRecordStore, CallQualityRecordStore>()
            .AddScoped<IContactCenterRetentionPolicy, CallQualityRecordRetentionPolicy>()
            .AddIndexProvider<CallQualityRecordIndexProvider>()
            .AddDataMigration<CallQualityRecordIndexMigrations>();

        AddJobs(services);
        services.AddPermissionProvider<ContactCenterPermissionProvider>();

        // The base feature adds no tab to the Contact Center settings screen. Each startup that adds one registers
        // the settings menu with it, so the menu never leads to an empty screen. AddNavigationProvider registers the
        // menu once however many startups add it.
    }

    // The work that runs once per site.
    private static void AddJobs(IServiceCollection services)
    {
        // Callers wait on these jobs, so they go on two minutes after the server of a run stopped.
        services.AddFastJobRecovery();
        services.AddJob<OutboxDispatchJob>(OutboxDispatchJob.Name, OutboxDispatchJob.Describe)
            .ReplaceBackgroundTask(OutboxDispatchJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.OutboxDispatchBackgroundTask");
        services.AddJob<ContactCenterRetentionJob>(ContactCenterRetentionJob.Name, ContactCenterRetentionJob.Describe)
            .ReplaceBackgroundTask(ContactCenterRetentionJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.ContactCenterRetentionBackgroundTask");
        services.AddJob<ContactCenterMetricRollupJob>(ContactCenterMetricRollupJob.Name, ContactCenterMetricRollupJob.Describe)
            .ReplaceBackgroundTask(ContactCenterMetricRollupJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.ContactCenterMetricRollupBackgroundTask");

        services.AddJob<DialerDecisionIndexBackfillJob>(DialerDecisionIndexBackfillJob.Name, DialerDecisionIndexBackfillJob.Describe)
            .ReplaceBackgroundTask(DialerDecisionIndexBackfillJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.DialerDecisionIndexBackfillBackgroundTask");
    }
}

/// <summary>
/// Registers the editors for the Contact Center configuration deployment steps when Orchard Deployment is enabled.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class ContactCenterDeploymentAdminStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDisplayDriver<DeploymentStep, AgentStateReasonCodeDeploymentStepDisplayDriver>();
        services.AddDisplayDriver<DeploymentStep, ContactCenterSkillDeploymentStepDisplayDriver>();
        services.AddDisplayDriver<DeploymentStep, ContactCenterQueueGroupDeploymentStepDisplayDriver>();
        services.AddDisplayDriver<DeploymentStep, ContactCenterQueueDeploymentStepDisplayDriver>();
        services.AddDisplayDriver<DeploymentStep, ContactCenterEntryPointDeploymentStepDisplayDriver>();
        services.AddDisplayDriver<DeploymentStep, ContactCenterDialerProfileDeploymentStepDisplayDriver>();
        services.AddDisplayDriver<DeploymentStep, ContactCenterVoiceMediaDeploymentStepDisplayDriver>();
    }
}

/// <summary>
/// Registers the Orchard Core Workflows bridge: a Contact Center workflow event activity and the
/// handler that triggers it for every published domain event. Available whenever the base Contact
/// Center feature and Orchard Core Workflows are both enabled, so no separate feature is required.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class ContactCenterWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IContactCenterWorkflowEventTypeProvider, ContactCenterWorkflowEventTypeProvider>();
        services.AddActivity<ContactCenterEvent, ContactCenterEventDisplayDriver>();
        services.AddScoped<IContactCenterEventHandler, ContactCenterWorkflowEventHandler>();
        services.TryAddScoped<IContactCenterEventAgentResolver, ContactCenterEventAgentResolver>();
        services.AddSingleton<ContactCenterWorkflowSubscriptionCache>();
        services.AddScoped<IContactCenterWorkflowSubscriptions, ContactCenterWorkflowSubscriptions>();
        services.AddScoped<IWorkflowTypeEventHandler, ContactCenterWorkflowSubscriptionInvalidator>();

        // Reaching a customer needs only the activity and its channel's processor, both of which come with the
        // Omnichannel Activities feature this one already depends on. Registering it here rather than under the
        // Dialer keeps an SMS-only tenant from having to enable outbound voice to send a message from a workflow.
        services.AddActivity<StartOmnichannelActivityTask, StartOmnichannelActivityTaskDisplayDriver>();
        services.AddActivity<AICallActionTask, AICallActionTaskDisplayDriver>();
        services.AddActivity<TransferAICallTask, TransferAICallTaskDisplayDriver>();
    }
}

/// <summary>
/// Registers what an agent's numbers are found from: the default phone and SMS numbers on the Contact Center settings
/// screen, the resolver of the numbers an agent calls and texts from, and the workflow task that writes them to the
/// workflow. They need the address list the numbers are picked from.
/// </summary>
[RequireFeatures(OmnichannelConstants.Features.ChannelEndpoints)]
public sealed class ContactCenterAgentNumbersStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IAgentAddressResolver, AgentAddressResolver>();
        services.AddSiteDisplayDriver<ContactCenterDefaultAddressSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(ContactCenterConstants.Settings.GroupId, ContactCenterPermissions.ManageContactCenter);
        services.AddNavigationProvider<ContactCenterSettingsAdminMenu>();
    }
}

/// <summary>
/// Registers the workflow task that finds the numbers an agent calls and texts from.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.Workflows, OmnichannelConstants.Features.ChannelEndpoints)]
public sealed class ContactCenterAgentNumbersWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<FindAgentNumbersTask, FindAgentNumbersTaskDisplayDriver>();
    }
}

/// <summary>
/// Registers the distributed-dependency health checks that only apply once Redis backs the deployment.
/// </summary>
/// <remarks>
/// The distributed lock, Redis connectivity, and SignalR backplane probes depend on services that only the
/// <c>OrchardCore.Redis</c> feature registers, so they are gated here rather than in the base feature. This
/// mirrors how the Voice feature owns the provider-ingress check: a check must never be registered by a feature
/// whose dependency closure cannot construct it.
/// </remarks>
[RequireFeatures(OrchardCoreFeatureIds.Redis, OrchardCoreFeatureIds.HealthChecks)]
public sealed class ContactCenterRedisHealthCheckStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContactCenterRedisHealthChecks();
    }
}

/// <summary>
/// Registers the health checks owned by the base Contact Center feature and maps the Contact Center
/// readiness and dependency probes, but only when the <c>OrchardCore.HealthChecks</c> feature is also
/// enabled so a deployment that does not use health checks never pays for them. The health-check options are
/// bound here for the same reason — nothing outside the health checks consumes them — so a deployment without
/// <c>OrchardCore.HealthChecks</c> neither binds nor validates them. The endpoints map here — rather than in
/// the base feature's <c>Configure</c> — because <c>MapHealthChecks</c> resolves the <c>HealthCheckService</c>
/// that only exists once <c>OrchardCore.HealthChecks</c> has registered it; mapping them unconditionally threw
/// at pipeline build time when health checks were not enabled.
/// </summary>
[RequireFeatures(OrchardCoreFeatureIds.HealthChecks)]
public sealed class ContactCenterHealthChecksStartup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    /// <summary>
    /// Initializes a new instance of the <see cref="ContactCenterHealthChecksStartup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The shell configuration used to bind the health-check options.</param>
    public ContactCenterHealthChecksStartup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddOptions<ContactCenterHealthCheckOptions>()
            .Bind(_shellConfiguration.GetSection("CrestApps:ContactCenter:HealthChecks"))
            .Validate(
                options => options.DeadLetterDegradedThreshold >= 1,
                "'CrestApps:ContactCenter:HealthChecks:DeadLetterDegradedThreshold' must be at least one.")
            .Validate(
                options => options.OverdueBacklogDegradedThreshold >= 1,
                "'CrestApps:ContactCenter:HealthChecks:OverdueBacklogDegradedThreshold' must be at least one.")
            .Validate(
                options => options.ConsecutiveFailuresBeforeUnready >= 1,
                "'CrestApps:ContactCenter:HealthChecks:ConsecutiveFailuresBeforeUnready' must be at least one.")
            .Validate(
                options => options.ConsecutiveSuccessesBeforeReady >= 1,
                "'CrestApps:ContactCenter:HealthChecks:ConsecutiveSuccessesBeforeReady' must be at least one.")
            .Validate(
                options => options.DeadLetterUnhealthyThreshold >= options.DeadLetterDegradedThreshold,
                "'CrestApps:ContactCenter:HealthChecks:DeadLetterUnhealthyThreshold' cannot be lower than 'DeadLetterDegradedThreshold'.")
            .Validate(
                options => options.OverdueBacklogUnhealthyThreshold >= options.OverdueBacklogDegradedThreshold,
                "'CrestApps:ContactCenter:HealthChecks:OverdueBacklogUnhealthyThreshold' cannot be lower than 'OverdueBacklogDegradedThreshold'.")
            .ValidateOnStart();

        services.AddSingleton<SharedHealthEndpointHazardState>();
        services.AddScoped<IModularTenantEvents, SharedHealthCheckEndpointValidator>();
        services.AddContactCenterSharedEndpointHealthCheck();

        services.AddContactCenterHealthChecks();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.AddContactCenterHealthEndpoints();
    }
}

/// <summary>
/// Lets the Contact Center Event name the user of an agent profile the event or its call records, when the agent
/// profiles are available.
/// </summary>
[Feature(ContactCenterConstants.Feature.AgentServices)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class ContactCenterWorkflowAgentsStartup : StartupBase
{
    public override int Order => 10;

    public override void ConfigureServices(IServiceCollection services)
    {
        services.Replace(ServiceDescriptor.Scoped<IContactCenterEventAgentResolver, AgentProfileEventAgentResolver>());
    }
}
