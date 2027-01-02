using CrestApps.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Services.Retention;
using CrestApps.OrchardCore.ContactCenter.Deployments.Sources;
using CrestApps.OrchardCore.ContactCenter.Deployments.Steps;
using CrestApps.OrchardCore.ContactCenter.Drivers;
using CrestApps.OrchardCore.ContactCenter.Endpoints;
using CrestApps.OrchardCore.ContactCenter.Handlers;
using CrestApps.OrchardCore.ContactCenter.Indexes;
using CrestApps.OrchardCore.ContactCenter.Jobs;
using CrestApps.OrchardCore.ContactCenter.Migrations;
using CrestApps.OrchardCore.ContactCenter.Recipes;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.ContactCenter.Workflows.Drivers;
using CrestApps.OrchardCore.ContactCenter.Workflows.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.Deployment;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Recipes;
using OrchardCore.Workflows.Helpers;

namespace CrestApps.OrchardCore.ContactCenter;

/// <summary>
/// Registers the Contact Center Work Distribution feature: queues, queue items, reservations, business hours,
/// availability-based assignment, and the policy-based routing strategies that distribute work to available
/// agents, together with their administration screens.
/// </summary>
[Feature(ContactCenterConstants.Feature.Queues)]
public sealed class QueuesStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddScoped<IActivityQueueGroupStore, ActivityQueueGroupStore>()
            .AddScoped<IActivityQueueGroupManager, ActivityQueueGroupManager>()
            .AddScoped<IActivityQueueStore, ActivityQueueStore>()
            .AddScoped<IActivityQueueManager, ActivityQueueManager>()
            .AddScoped<ISupervisorQueueAuthorizationService, SupervisorQueueAuthorizationService>()
            .AddScoped<IContactCenterSkillStore, ContactCenterSkillStore>()
            .AddScoped<IContactCenterSkillManager, ContactCenterSkillManager>()
            .AddScoped<IQueueItemStore, QueueItemStore>()
            .AddScoped<IQueueItemManager, QueueItemManager>()
            .AddScoped<IActivityReservationStore, ActivityReservationStore>()
            .AddScoped<IActivityReservationManager, ActivityReservationManager>()
            .AddScoped<IActivityQueueService, ActivityQueueService>()
            .AddScoped<ActivityReservationService>()
            .AddScoped<IActivityReservationService>(static sp => sp.GetRequiredService<ActivityReservationService>())
            .AddScoped<IActivityReservationReclaimer>(static sp => sp.GetRequiredService<ActivityReservationService>())
            .AddScoped<IReservationDeadlineExpirer>(static sp => sp.GetRequiredService<ActivityReservationService>())
            .AddScoped<IContactCenterRetentionPolicy, QueueItemRetentionPolicy>()
            .AddScoped<IContactCenterRetentionPolicy, ActivityReservationRetentionPolicy>()
            .AddScoped<ContactCenterAdminFormOptionsProvider>()
            .AddScoped<IHandoffQueueOptionsProvider, ContactCenterHandoffQueueOptionsProvider>();

        // This feature owns queues, so work stranded in one is something it can heal; it replaces the do-nothing
        // default the base feature registers for tenants that have no queues.
        services.Replace(ServiceDescriptor.Scoped<IAgentWorkStateHealingService, AgentWorkStateHealingService>());

        // Chooses which of an agent's queues to serve next; reservation still runs through AssignNextAsync.
        services.AddScoped<IAgentWorkSelector, AgentWorkSelector>();

        // In-queue treatment: the policy decides what a waiting caller hears, the provider makes them hear it,
        // and the default provider plays nothing so a tenant with no voice provider is silent rather than
        // throwing at somebody who is already on hold.
        services.AddScoped<IQueuedCallbackService, QueuedCallbackService>();
        services.TryAddScoped<IQueueTreatmentProvider, NoQueueTreatmentProvider>();

        // The sweep that plays it. It also runs the overflow due-times, because both are timing-sensitive in
        // the same way and reading the queues twice on two schedules would be the same work done twice.
        services.AddScoped<IQueueTreatmentService, QueueTreatmentService>();
        services.AddJob<QueueTreatmentJob>(QueueTreatmentJob.Name, QueueTreatmentJob.Describe)
            .ReplaceBackgroundTask(QueueTreatmentJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.QueueTreatmentBackgroundTask");

        // Indexes the dialer profile of queue items saved before the queue item index carried it, outside activation.
        services.AddJob<QueueItemDialerProfileIndexBackfillJob>(QueueItemDialerProfileIndexBackfillJob.Name, QueueItemDialerProfileIndexBackfillJob.Describe)
            .ReplaceBackgroundTask(QueueItemDialerProfileIndexBackfillJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.QueueItemDialerProfileIndexBackfillBackgroundTask");

        // Queue size and maximum-wait limits. Sending a waiting caller to voicemail needs a live call to move,
        // which only a voice feature has, so the default sink declines and Voice replaces it.
        services.AddScoped<IQueueLimitService, QueueLimitService>();
        services.TryAddScoped<IWaitingCallVoicemailSink, NoWaitingCallVoicemailSink>();

        // Shared Contact Center configuration cache. The Business Hours feature also registers it; TryAdd keeps a
        // single instance whichever feature configures services first.
        services.TryAddSingleton<IContactCenterConfigurationCache, ContactCenterConfigurationCache>();

        services
            .AddScoped<ICatalogEntryHandler<ActivityQueueGroup>, ActivityQueueGroupHandler>()
            .AddScoped<ICatalogEntryHandler<ActivityQueue>, ActivityQueueHandler>()
            .AddScoped<ICatalogEntryHandler<ActivityQueue>, ContactCenterConfigurationCacheInvalidationHandler<ActivityQueue>>()
            .AddScoped<ICatalogEntryHandler<ContactCenterSkill>, ContactCenterSkillHandler>()
            .AddScoped<ICatalogEntryHandler<ContactCenterSkill>, ContactCenterConfigurationCacheInvalidationHandler<ContactCenterSkill>>()
            .AddIndexProvider<ActivityQueueGroupIndexProvider>()
            .AddDataMigration<ActivityQueueGroupIndexMigrations>()
            .AddIndexProvider<ActivityQueueIndexProvider>()
            .AddDataMigration<ActivityQueueIndexMigrations>()
            .AddIndexProvider<ContactCenterSkillIndexProvider>()
            .AddDataMigration<ContactCenterSkillIndexMigrations>()
            .AddIndexProvider<QueueItemIndexProvider>()
            .AddDataMigration<QueueItemIndexMigrations>()
            .AddIndexProvider<ActivityReservationIndexProvider>()
            .AddDataMigration<ActivityReservationIndexMigrations>();

        // Queue and skill administration screens. (Business hours are Business Hours schedules, administered by
        // the Business Hours module.)
        services
            .AddDisplayDriver<ActivityQueueGroup, ActivityQueueGroupDisplayDriver>()
            .AddDisplayDriver<ActivityQueue, ActivityQueueDisplayDriver>();

        services.AddNavigationProvider<ContactCenterAdminMenu>();

        // Policy-based routing strategies and activity assignment orchestration.
        services
            .AddScoped<IActivityRoutingService, ActivityRoutingService>()
            .AddScoped<IActivityRoutingStrategy, RequiredSkillsRoutingStrategy>()
            .AddScoped<IActivityRoutingStrategy, PreferredSkillsRoutingStrategy>()
            .AddScoped<IActivityRoutingStrategy, CapacityRoutingStrategy>()
            .AddScoped<IActivityRoutingStrategy, StickyAgentRoutingStrategy>()
            .AddScoped<IActivityRoutingStrategy, LongestIdleRoutingStrategy>()
            .AddScoped<IActivityRoutingStrategy, RoundRobinRoutingStrategy>()
            .AddScoped<IActivityRoutingStrategy, LeastBusyRoutingStrategy>()
            .AddScoped<IActivityAssignmentService, ActivityAssignmentService>()
            .AddScoped<IQueuedWorkWithdrawalService, QueuedWorkWithdrawalService>()
            .AddScoped<IOrphanedActivityRecoveryService, OrphanedActivityRecoveryService>()
            // A dialer attempt that never reached an agent is completed by the dialer with the disposition for how it
            // ended, from wherever the ending is found: the call's own end, a refused dial, the recovery sweep.
            .AddScoped<IDialerAttemptFinalizer, DialerAttemptFinalizer>()
            // A campaign record still cooling down after its last attempt, or scheduled for later, waits at the back
            // of its queue instead of having an agent reserved for it.
            .AddScoped<IQueuedDialerWorkGate, QueuedDialerWorkGate>()
            // Explains why queued work is not being handed to agents, from the decisions the dispatcher already makes.
            .AddScoped<IDialerDispatchDiagnosticsService, DialerDispatchDiagnosticsService>();

        // An activity that leaves the routable set through the CRM (purged, cancelled, completed, deleted) takes its
        // queued work out of the queue, so routing never offers an agent an activity that is already finished.
        services.AddScoped<ICatalogEntryHandler<OmnichannelActivity>, ContactCenterActivityRoutabilityHandler>();

        services.AddScoped<IContactCenterFeatureLifecycleParticipant>(serviceProvider =>
            new ContactCenterFeatureWorkLifecycleParticipant(
                ContactCenterConstants.Feature.Queues,
                serviceProvider.GetRequiredService<IContactCenterFeatureWorkManager>(),
                serviceProvider.GetRequiredService<IOptions<ContactCenterFeatureLifecycleOptions>>()));

        // Deadlines are enforced when they fall due, not when a sweep next runs. Orchard runs a tenant's background
        // tasks one after another, and several of ours hold that loop for most of a minute, so an offer that only a
        // sweep expires kept its caller ringing for more than a minute past a thirty-second window. The sweeps stay
        // as the durable backstop for restarts, other nodes, and anything the in-process deadline missed.
        services.TryAddSingleton<IContactCenterDeadlineScheduler, ContactCenterDeadlineScheduler>();
        services.AddScoped<IContactCenterEventHandler, OfferDeadlineEventHandler>();
        services
            .AddScoped<IQueueWaitDeadlineEnforcer, QueueWaitDeadlineEnforcer>()
            .AddScoped(sp => new Lazy<IQueueWaitDeadlineEnforcer>(sp.GetRequiredService<IQueueWaitDeadlineEnforcer>))
            .AddScoped<IContactCenterEventHandler, QueueWaitDeadlineEventHandler>();
        services
            .AddScoped<IQueueTreatmentDeadlineEnforcer, QueueTreatmentDeadlineEnforcer>()
            .AddScoped(sp => new Lazy<IQueueTreatmentDeadlineEnforcer>(sp.GetRequiredService<IQueueTreatmentDeadlineEnforcer>))
            .AddScoped<IContactCenterEventHandler, QueueTreatmentDeadlineEventHandler>();

        // The deadlines are in process, so a restart loses them; the tenant re-arms them for the open work once it has
        // started, rather than leaving a ringing offer to the once-a-minute sweep.
        services.AddScoped<IModularTenantEvents, ContactCenterDeadlineRearm>();

        // Callers wait on these jobs, so they go on two minutes after the server of a run stopped.
        services.AddFastJobRecovery();
        services.AddJob<ReservationExpiryJob>(ReservationExpiryJob.Name, ReservationExpiryJob.Describe)
            .ReplaceBackgroundTask(ReservationExpiryJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.ReservationExpiryBackgroundTask");
        services.AddJob<DirectRingTimeoutJob>(DirectRingTimeoutJob.Name, DirectRingTimeoutJob.Describe)
            .ReplaceBackgroundTask(DirectRingTimeoutJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.DirectRingTimeoutBackgroundTask");
        services.AddJob<OrphanedActivityRecoveryJob>(OrphanedActivityRecoveryJob.Name, OrphanedActivityRecoveryJob.Describe)
            .ReplaceBackgroundTask(OrphanedActivityRecoveryJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.OrphanedActivityRecoveryBackgroundTask");
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.AddQueueSearchEndpoint();
    }
}

/// <summary>
/// Registers the deployment steps that export the routing configuration owned by the queues feature.
/// </summary>
[Feature(ContactCenterConstants.Feature.Queues)]
[RequireFeatures(OrchardCoreFeatureIds.Deployment)]
public sealed class QueuesDeploymentStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddDeployment<ContactCenterSkillDeploymentSource, ContactCenterSkillDeploymentStep>();
        services.AddDeployment<ContactCenterQueueGroupDeploymentSource, ContactCenterQueueGroupDeploymentStep>();
        services.AddDeployment<ContactCenterQueueDeploymentSource, ContactCenterQueueDeploymentStep>();
    }
}

/// <summary>
/// Registers the recipe steps that import the routing configuration owned by the queues feature.
/// </summary>
[Feature(ContactCenterConstants.Feature.Queues)]
[RequireFeatures(OrchardCoreFeatureIds.RecipesCore)]
public sealed class QueuesRecipesStartup : StartupBase
{
    /// <inheritdoc/>
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddRecipeExecutionStep<ContactCenterSkillStep>();
        services.AddRecipeExecutionStep<ContactCenterQueueGroupStep>();
        services.AddRecipeExecutionStep<ContactCenterQueueStep>();
    }
}

/// <summary>
/// Registers the Enqueue Activity workflow task, available only when both Orchard Core Workflows and the
/// Queues feature are enabled so the required queue service is always resolvable.
/// </summary>
[Feature(ContactCenterConstants.Feature.Queues)]
[RequireFeatures(OrchardCoreFeatureIds.Workflows)]
public sealed class ContactCenterQueuesWorkflowsStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddActivity<EnqueueActivityTask, EnqueueActivityTaskDisplayDriver>();

        // Transferring to a human always lands in a queue — even the phone handoff seats the live call in one
        // before it is offered — so this belongs to the Queues feature rather than to either channel's module.
        // The per-channel handoff implementations are resolved as a set and may legitimately be empty.
        services.AddActivity<TransferToAgentTask, TransferToAgentTaskDisplayDriver>();
    }
}

/// <summary>
/// Registers the health checks owned by the Contact Center Queues feature, but only when the
/// <c>OrchardCore.HealthChecks</c> feature is also enabled so a deployment that does not use health checks never
/// pays for them.
/// </summary>
[Feature(ContactCenterConstants.Feature.Queues)]
[RequireFeatures(OrchardCoreFeatureIds.HealthChecks)]
public sealed class ContactCenterQueuesHealthChecksStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContactCenterQueuesHealthChecks();
    }
}
