using CrestApps.OrchardCore.ContactCenter.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Services.Retention;
using CrestApps.OrchardCore.ContactCenter.Drivers;
using CrestApps.OrchardCore.ContactCenter.Endpoints;
using CrestApps.OrchardCore.ContactCenter.Handlers;
using CrestApps.OrchardCore.ContactCenter.Indexes;
using CrestApps.OrchardCore.ContactCenter.Jobs;
using CrestApps.OrchardCore.ContactCenter.Migrations;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Core.Services;
using CrestApps.OrchardCore.Telephony.Models;
using CrestApps.OrchardCore.Telephony.Services;
using CrestApps.OrchardCore.Webhooks;
using CrestApps.OrchardCore.Webhooks.Core.Models;
using CrestApps.OrchardCore.Webhooks.Core.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using OrchardCore.Admin;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.Modules;
using OrchardCore.Navigation;

namespace CrestApps.OrchardCore.ContactCenter;

/// <summary>
/// Registers the Voice Contact Center Call Router that routes inbound and outbound voice calls while
/// Telephony providers execute media operations.
/// </summary>
[Feature(ContactCenterConstants.Feature.Voice)]
public sealed class VoiceStartup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;
    private readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="VoiceStartup"/> class.
    /// </summary>
    /// <param name="shellConfiguration">The shell configuration used to bind voice ingress options.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public VoiceStartup(IShellConfiguration shellConfiguration, IStringLocalizer<VoiceStartup> stringLocalizer)
    {
        _shellConfiguration = shellConfiguration;
        S = stringLocalizer;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddOptions<ProviderWebhookIngressOptions>()
            .Bind(_shellConfiguration.GetSection("CrestApps:ContactCenter:WebhookIngress"))
            .Validate(
                options => options.ConcurrencyPermitLimit > 0 &&
                    options.ConcurrencyPermitLimit <= 1024 &&
                    options.RatePermitLimit is > 0 and <= 100_000 &&
                    options.RatePeriodSeconds is > 0 and <= 3600 &&
                    options.MaximumDeliveryAgeSeconds is > 0 and <= 86_400 &&
                    options.MaximumFutureSkewSeconds is >= 0 and <= 3600,
                "Webhook ingress rate, concurrency, period, delivery-age, or future-skew values are outside their supported ranges.")
            .ValidateOnStart();

        services
            .AddOptions<BaseVoiceVerificationOptions>()
            .Bind(_shellConfiguration.GetSection("CrestApps:ContactCenter:BaseVoiceVerification"))
            .Validate(
                options => !options.AudioVerificationAcknowledged
                    || !string.IsNullOrWhiteSpace(options.AudioVerificationEvidenceReference),
                "'CrestApps:ContactCenter:BaseVoiceVerification:AudioVerificationAcknowledged' cannot be set without also supplying 'AudioVerificationEvidenceReference', which must point at the retained base-voice acceptance evidence.")
            .ValidateOnStart();

        services.AddScoped<IModularTenantEvents, BaseVoiceVerificationStartupCheck>();

        // Calls are something a phone number does, so voice offers that capability on the phone numbers in the
        // address list for every tenant that has voice, whichever of the voice features it enabled.
        services.AddOmnichannelAddressCapability(OmnichannelAddressTypes.PhoneNumber, OmnichannelConstants.Channels.Phone, capability =>
        {
            capability.DisplayName = S["Voice calls"];
            capability.Description = S["Calls to and from this number."];
        });

        // A phone number can carry a line of agents who dial out from it. The soft phone and the dialer present that
        // number as the caller ID of the calls those agents place; this replaces the Telephony default that gives
        // nobody a line.
        services.Replace(ServiceDescriptor.Scoped<IOutboundLineResolver, ChannelEndpointOutboundLineResolver>());

        // The numbers agents dial out from belong to the tenant, so no transfer is ever sent back to one.
        services.AddScoped<IContactCenterOwnNumberSource, OutboundLineOwnNumberSource>();
        services.AddDisplayDriver<OmnichannelChannelEndpoint, OutboundLineEndpointDisplayDriver>();
        services.AddScoped<IChannelEndpointRule, OutboundLineEndpointRule>();

        services
            .AddScoped<IInboundContactLookup, InboundContactLookup>()
            .AddScoped<IInboundVoiceEventSink, InboundVoiceEventSink>()
            .AddScoped<IInboundVoiceInteractionProbe, InboundVoiceInteractionProbe>()
            .AddScoped<IContactCenterVoiceProviderResolver, ContactCenterVoiceProviderResolver>()
            .AddScoped<IContactCenterAgentLegFailureService, ContactCenterAgentLegFailureService>()
            // Records when a person answers an automated dialer call and whether an agent reached them in time, and
            // plays the abandoned-call message when none can. A no-op for every other call.
            .AddScoped<IDialerAbandonmentTracker, DialerAbandonmentTracker>()
            .AddScoped<IContactCenterCallCommandService, ContactCenterCallCommandService>()
            // Rings the agent's device while a voice offer is still ringing, and joins or hangs up that leg.
            .AddScoped<IAgentPreDialLegStore, DistributedCacheAgentPreDialLegStore>()
            .AddScoped<IAgentPreDialCoordinator, AgentPreDialCoordinator>()
            .AddScoped(sp => new Lazy<IAgentPreDialCoordinator>(sp.GetRequiredService<IAgentPreDialCoordinator>))
            .AddScoped<IContactCenterEventHandler, AgentPreDialEventHandler>()
            .AddScoped<IProviderCommandStore, ProviderCommandStore>()
            .AddScoped<IProviderCommandManager, ProviderCommandManager>()
            .AddScoped<IContactCenterRetentionPolicy, ProviderCommandRetentionPolicy>()
            .AddScoped<IProviderCommandStateService, ProviderCommandStateService>()
            .AddScoped<IProviderCommandTypeExecutor, DialProviderCommandTypeExecutor>()
            .AddScoped<IProviderCommandTypeExecutor, AnswerProviderCommandTypeExecutor>()
            .AddScoped<IProviderCommandTypeExecutor, RejectProviderCommandTypeExecutor>()
            .AddScoped<IProviderCommandTypeExecutor, SendToVoicemailProviderCommandTypeExecutor>()
            .AddScoped<IProviderCommandProcessor, ProviderCommandProcessor>()
            .AddScoped<IProviderCallStateReconciler, ProviderCallStateReconciler>()
            .AddScoped<IProviderVoiceEventService, ProviderVoiceEventService>()
            .AddScoped<IProviderVoiceEventSink, ProviderVoiceEventSink>()
            .AddScoped<INormalizedVoiceEventHandler, ContactCenterVoiceProjection>()
            .AddScoped<IProviderWebhookInboxHandler, ProviderVoiceEventInboxHandler>()
            .AddScoped<IProviderVoiceOfferSynchronizationService, ProviderVoiceOfferSynchronizationService>()

            // Lets the automated voice module tell the queue that a caller it handed over has hung up. Registered
            // here because it is the Contact Center that owns queues; the voice module resolves it optionally and
            // runs without it.
            .AddScoped<IQueuedCallerAbandonmentHandler, QueuedCallerAbandonmentHandler>()

            // Lets the automated voice module report an automated call's answer, answerer and ending into the audit
            // log, and the soft phone report an agent's extension and browser calls, neither knowing the log exists.
            .AddScoped<IAutomatedVoiceCallObserver, ContactCenterAutomatedVoiceCallObserver>()
            .AddScoped<ITelephonyCallObserver, ContactCenterTelephonyCallObserver>()
            // Holds the agent places from the soft phone, which a provider holding in the browser never reports.
            .AddScoped<IAgentCallHoldRecorder, AgentCallHoldRecorder>()
            .AddScoped<ITelephonyCallHoldObserver, ContactCenterTelephonyCallHoldObserver>()
            .AddSingleton<IProviderWebhookIngressLimiter, ProviderWebhookIngressLimiter>()
            .AddScoped<IContactCenterTransferService, ContactCenterTransferService>()
            .AddScoped<IContactCenterMonitoringService, ContactCenterMonitoringService>()
            // What a supervisor's own leg reports, and the supervisors a call still had when it ended.
            .AddScoped<ISupervisorLegEventSink, SupervisorLegEventSink>()
            .AddScoped<IContactCenterEventHandler, ContactCenterSupervisorLegReleaseHandler>()
            .AddScoped<ICallControlAuthorizationService, CallControlAuthorizationService>()
            .AddScoped<ITransferDestinationResolver, TransferDestinationResolver>()
            // Attended transfer as the three phases it is, recorded against the call so a supervisor can see a
            // customer held while their agent talks to somebody else.
            .AddScoped<IConsultTransferService, ConsultTransferService>()
            // Transfers the soft phone asks for: blind ones routed through the Contact Center's own offers, warm ones
            // driven through the consult, and the leg events a provider reports for the consult's destination.
            .AddScoped<ITransferAgentReleaseService, TransferAgentReleaseService>()
            .AddScoped<ITransferredCallRouter, TransferredCallRouter>()
            .AddScoped<IWarmTransferService, WarmTransferService>()
            .AddScoped<IConsultLegEventSink, ConsultLegEventSink>()
            .AddScoped(sp => new Lazy<IConsultTransferService>(sp.GetRequiredService<IConsultTransferService>))
            .AddScoped(sp => new Lazy<IAgentPresenceManager>(sp.GetRequiredService<IAgentPresenceManager>))
            .AddScoped<IContactCenterEventHandler, ContactCenterTransferCallEndedHandler>()
            // With Voice enabled, the soft-phone transfer field resolves through the curated destination catalog
            // rather than accepting whatever an agent types.
            .Replace(ServiceDescriptor.Scoped<ITransferTargetPolicy, ContactCenterTransferTargetPolicy>())
            // Voice is the feature that has a provider to reconcile against, so it replaces the do-nothing
            // default the base feature registers.
            .Replace(ServiceDescriptor.Scoped<IProviderCallStateSynchronizationService, ProviderCallStateSynchronizationService>())
            .AddScoped<IContactCenterEventHandler, ContactCenterVoiceOfferReconciliationHandler>()
            // A provider that joins the agent through a leg of its own does not always hang that leg up when the
            // caller's goes, so the call ending releases it.
            .AddScoped<IContactCenterEventHandler, ContactCenterAgentLegReleaseHandler>()
            .AddScoped<IContactCenterEventHandler, ReofferVoiceWorkHandler>()
            // A dialed number the network reports not in service is completed and marked without an agent.
            .AddScoped<IContactCenterEventHandler, DialerNotInServiceHandler>()
            // Every other dialer attempt that ended before an agent was connected is dispositioned without an agent.
            .AddScoped<IContactCenterEventHandler, DialerAttemptOutcomeHandler>()
            .AddScoped<IVoiceQueueOfferService, VoiceQueueOfferService>()
            .AddScoped<IDirectHoldTimeoutService, DirectHoldTimeoutService>()
            .AddScoped<IInboundVoiceCallProcessor, InboundVoiceCallProcessor>()
            // Answers a call an entry point hands to an AI voice agent, once the routing has committed.
            .AddScoped<IInboundAIVoiceAnswererDispatcher, InboundAIVoiceAnswererDispatcher>()
            // The processor asks this for the priority a caller is queued at. With no contributors it returns the
            // configured priority unchanged; Inbound Voice adds the caller-based contributors that can raise it.
            .AddScoped<IInboundPriorityResolver, InboundPriorityResolver>()
            // Voice has a live call to move, so it replaces the declining sink the queues feature registers
            // for a queue's maximum-wait voicemail action.
            .Replace(ServiceDescriptor.Scoped<IWaitingCallVoicemailSink, InboundVoiceWaitingCallVoicemailSink>())
            .AddScoped<IOmnichannelHandoffService, VoiceAgentHandoffService>()
            .AddScoped<VoiceContactCenterCallRouter>()
            .AddScoped<IVoiceContactCenterCallRouter>(sp => sp.GetRequiredService<VoiceContactCenterCallRouter>())
            .AddScoped<IInboundVoiceService>(sp => sp.GetRequiredService<VoiceContactCenterCallRouter>())
            // Inbound routing publishes events, and the publisher constructs the handler that re-offers declined
            // work. The lazy wrapper is what lets that handler declare the dependency instead of fetching it from
            // the container, without the two constructing each other.
            .AddScoped(sp => new Lazy<IInboundVoiceService>(sp.GetRequiredService<IInboundVoiceService>))
            // Admitting a call asks whether the queue is full; a full queue sends the caller to voicemail; that
            // path is the processor again. Deferring the last hop is what keeps the graph constructible.
            .AddScoped(sp => new Lazy<IInboundVoiceCallProcessor>(sp.GetRequiredService<IInboundVoiceCallProcessor>))
            .AddScoped<IIncomingCallContextProvider, ContactCenterIncomingCallContextProvider>()
            .AddScoped<ContactCenterVoiceLifecycleParticipant>()
            .AddScoped<IContactCenterFeatureLifecycleParticipant>(serviceProvider =>
                serviceProvider.GetRequiredService<ContactCenterVoiceLifecycleParticipant>());

        services
            .AddIndexProvider<ProviderCommandIndexProvider>()
            .AddDataMigration<ProviderCommandIndexMigrations>();

        // Each call leg's quality, from the agent's soft phone and from the provider, stored against the call and
        // agent it belongs to. The store itself is registered by the base feature, for the reports.
        services
            .AddScoped<ICallQualityObserver, ContactCenterCallQualityObserver>()
            .AddScoped<ICallQualityAlertService, CallQualityAlertService>();

        AddJobs(services);

        // The approved external transfer destinations tab of the Contact Center settings. Voice owns it: only Voice
        // and the features built on it transfer to the catalog, and the dial destination policy that validates each
        // number comes with Telephony, which Voice depends on.
        services
            .AddResourceConfiguration<ContactCenterExternalTransferResourceConfiguration>()
            .AddSiteDisplayDriver<ContactCenterExternalTransferSettingsDisplayDriver>();
        services.AddSiteSettingsPermission(ContactCenterConstants.Settings.GroupId, ContactCenterPermissions.ManageContactCenter);
        services.AddNavigationProvider<ContactCenterSettingsAdminMenu>();
    }

    // The work that runs once per site.
    private static void AddJobs(IServiceCollection services)
    {
        // Callers wait on these jobs, so they go on two minutes after the server of a run stopped.
        services.AddFastJobRecovery();
        services.AddJob<ProviderCommandRecoveryJob>(ProviderCommandRecoveryJob.Name, ProviderCommandRecoveryJob.Describe)
            .ReplaceBackgroundTask(ProviderCommandRecoveryJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.ProviderCommandRecoveryBackgroundTask");

        services.AddJob<ProviderCallStateReconciliationJob>(ProviderCallStateReconciliationJob.Name, ProviderCallStateReconciliationJob.Describe)
            .ReplaceBackgroundTask(ProviderCallStateReconciliationJob.Name, "CrestApps.OrchardCore.ContactCenter.BackgroundTasks.ProviderCallStateReconciliationBackgroundTask");
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes
            .AddVoiceOfferEndpoints();
    }

}

/// <summary>
/// Registers the Contact Center projection that synchronizes server-side voice state with the Telephony soft phone.
/// This projection is integration glue that activates whenever Contact Center Voice, Contact Center Real-Time, and the
/// Telephony soft phone are all enabled, rather than a separately selectable feature.
/// </summary>
[Feature(ContactCenterConstants.Feature.Voice)]
[RequireFeatures(ContactCenterConstants.Feature.RealTime, TelephonyConstants.Feature.SoftPhoneCore)]
public sealed class VoiceSoftPhoneStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services
            .AddScoped<IContactCenterEventHandler, ContactCenterSoftPhoneEventHandler>()
            // Settles the call-history entry of an offer that ended without an accept, which the projection has
            // already left behind for the next agent.
            .AddScoped<IContactCenterEventHandler, OfferCallHistorySettlementHandler>()
            // Tells the agent's other open soft phones an offer was answered from inside the accept, so they stop
            // ringing at once instead of when the outbox delivers the durable event.
            .AddScoped<IContactCenterOfferAnsweredNotifier, ContactCenterOfferAnsweredNotifier>()
            // The soft phone's transfer panel for Contact Center calls, and the call leaving the phone of the agent
            // who transferred it.
            .AddScoped<IContactCenterTransferDirectoryService, ContactCenterTransferDirectoryService>()
            .AddScoped<ISoftPhoneExtensionTransferTargetResolver, SoftPhoneExtensionTransferTargetResolver>()
            .AddScoped<IContactCenterEventHandler, ContactCenterSoftPhoneTransferEventHandler>()
            .AddDisplayDriver<SoftPhoneWidget, ContactCenterSoftPhoneWidgetDisplayDriver>();

        services.AddResourceConfiguration<ContactCenterSoftPhoneResourceConfiguration>();
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        var adminOptions = serviceProvider.GetRequiredService<IOptions<AdminOptions>>().Value;
        routes.AddAgentSoftPhoneEndpoints(adminOptions.AdminUrlPrefix);
        routes.AddAgentSoftPhoneTransferEndpoints(adminOptions.AdminUrlPrefix);
    }
}

/// <summary>
/// Registers the health checks owned by the Contact Center Voice feature, but only when the
/// <c>OrchardCore.HealthChecks</c> feature is also enabled so a deployment that does not use health checks never
/// pays for them.
/// </summary>
[Feature(ContactCenterConstants.Feature.Voice)]
[RequireFeatures(OrchardCoreFeatureIds.HealthChecks)]
public sealed class VoiceHealthChecksStartup : StartupBase
{
    public override void ConfigureServices(IServiceCollection services)
    {
        services.AddContactCenterVoiceHealthChecks();
    }
}
