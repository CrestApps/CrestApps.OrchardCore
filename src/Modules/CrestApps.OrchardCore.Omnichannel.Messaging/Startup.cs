using CrestApps.OrchardCore.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Core.Http;
using CrestApps.OrchardCore.Diagnostics;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Attachments;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Outreach;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services.Routers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services.Routing;
using CrestApps.OrchardCore.Omnichannel.Messaging.Drivers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Endpoints;
using CrestApps.OrchardCore.Omnichannel.Messaging.Filters;
using CrestApps.OrchardCore.Omnichannel.Messaging.Handlers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Hubs;
using CrestApps.OrchardCore.Omnichannel.Messaging.Indexes;
using CrestApps.OrchardCore.Omnichannel.Messaging.Jobs;
using CrestApps.OrchardCore.Omnichannel.Messaging.Migrations;
using CrestApps.OrchardCore.Omnichannel.Messaging.Notifications;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using OrchardCore.Data;
using OrchardCore.Data.Migration;
using OrchardCore.DisplayManagement;
using OrchardCore.DisplayManagement.Handlers;
using OrchardCore.Environment.Shell;
using OrchardCore.Environment.Shell.Configuration;
using OrchardCore.FileStorage.FileSystem;
using OrchardCore.Modules;
using OrchardCore.Navigation;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Omnichannel.Messaging;

/// <summary>
/// Registers the Omnichannel Messaging workspace: the channel registry, the conversation catalog, the inbound
/// routing pipeline every channel feeds, the two-way send service, and the workspace UI. It registers no channel
/// itself; a channel feature (SMS, and later email, WhatsApp and the like) adds one with
/// <c>AddMessagingChannel&lt;TChannel&gt;()</c> and feeds its inbound traffic to <see cref="IMessagingInboundProcessor"/>.
/// </summary>
public sealed class Startup : StartupBase
{
    private readonly IShellConfiguration _shellConfiguration;

    public Startup(IShellConfiguration shellConfiguration)
    {
        _shellConfiguration = shellConfiguration;
    }

    public override void ConfigureServices(IServiceCollection services)
    {
        // Workspace tunables (thread lock waits, inbox page size, outbox batching).
        services.Configure<MessagingWorkspaceOptions>(_shellConfiguration.GetSection("CrestApps:Omnichannel:Messaging"));

        // The registry of the channels enabled on the tenant. Each channel feature adds its own.
        services.AddScoped<IMessagingChannelResolver, MessagingChannelResolver>();

        // Conversation catalog.
        services
            .AddScoped<IMessagingConversationStore, MessagingConversationStore>()
            .AddScoped<IMessagingConversationManager, MessagingConversationManager>();

        // A converted lead's threads move to the contact it became.
        services.AddScoped<ILeadConversionRepointer, MessagingLeadConversionRepointer>();

        // Canned-response template catalog.
        services
            .AddScoped<IMessageTemplateStore, MessageTemplateStore>()
            .AddScoped<IMessageTemplateManager, MessageTemplateManager>()
            .AddScoped<ICatalogEntryHandler<MessageTemplate>, MessageTemplateHandler>()
            .AddScoped<IMessageTemplateRenderer, LiquidMessageTemplateRenderer>();

        // Broadcast catalog + fan-out.
        services
            .AddScoped<IMessagingBroadcastStore, MessagingBroadcastStore>()
            .AddScoped<IMessagingBroadcastManager, MessagingBroadcastManager>()
            .AddScoped<IMessagingBroadcastService, MessagingBroadcastService>()
            .AddScoped<ICatalogEntryHandler<MessagingBroadcast>, MessagingBroadcastHandler>();

        // Broadcasts are sent by the outreach engine: their recipient list is the audience, the messaging channels are
        // the sender, the engine skips recipients who opted out of the channel, and the run's progress is copied back onto the broadcast.
        services
            .AddOutreachAudienceSource<MessagingBroadcastAudienceSource>()
            .AddOutreachChannelSender<MessagingOutreachChannelSender>()
            .AddOutreachRunObserver<MessagingBroadcastRunObserver>();

        // Two-way send, through whichever channel the conversation runs on.
        services.AddScoped<IMessagingConversationService, MessagingConversationService>();

        // Handing a conversation to another person or back to a queue, and the names the workspace shows for agents.
        services
            .AddScoped<IMessagingConversationTransferService, MessagingConversationTransferService>()
            .AddScoped<IMessagingAgentNameProvider, MessagingAgentNameProvider>();

        // A conversation is authorized against ViewAllMessagingConversations; this handler grants the agent whose
        // conversation it is through the narrower own and queue permissions.
        services.AddScoped<IAuthorizationHandler, MessagingConversationAuthorizationHandler>();

        // The handler takes the authorization service lazily, because that service is what runs it.
        services.TryAddScoped(sp => new Lazy<IAuthorizationService>(sp.GetRequiredService<IAuthorizationService>));

        // Inbound routing chain (deterministic order via IMessagingInboundRouter.Order). The routed (push) router
        // is contributed by the Routed Distribution feature, which owns the Work Distribution dependency.
        services
            .AddScoped<IMessagingInboundRouter, AutoReplyRouter>()
            .AddScoped<IMessagingInboundRouter, ReassignmentRouter>()
            .AddScoped<IMessagingInboundRouter, HandoffQueueRouter>()
            .AddScoped<IMessagingInboundRouter, ExistingConversationRouter>()
            .AddScoped<IMessagingInboundRouter, EndpointRouteRouter>()
            .AddScoped<IMessagingInboundRouter, FallbackRouter>();

        // The one entry point every ownership decision goes through, whatever triggered it, and where it learns which
        // inbound entry point answers the conversation's number.
        services.AddScoped<IMessagingConversationRouter, MessagingConversationRouter>();
        services.AddScoped<IMessagingInboundRoutingResolver, MessagingInboundRoutingResolver>();

        // The first-response clock and the pass that announces the threads that missed it.
        // A tenant with no Work Distribution has no queues, so the null reader reports every lookup as not
        // found and the SLA and quiet-hours paths take their no-policy branch. Work Distribution replaces it.
        services.TryAddScoped<IMessagingQueuePolicyReader, NullMessagingQueuePolicyReader>();
        services.AddScoped<IMessagingFirstResponseSlaService, MessagingFirstResponseSlaService>();

        // The contact time zone quiet hours are judged in, and the guard that reads it for the channels that
        // observe quiet hours.
        services.AddScoped<IMessagingContactTimeZoneResolver, MessagingContactTimeZoneResolver>();
        services.AddScoped<MessagingQuietHoursGuard>();

        // The background run makes one pass and holds an in-process deadline for the next, instead of looping inside
        // its minute. The scheduler is the Contact Center one, shared with the queues feature when both are on.
        services.AddScoped<MessagingFirstResponseSlaSweep>();
        services.TryAddSingleton<IContactCenterDeadlineScheduler, ContactCenterDeadlineScheduler>();

        // Per-agent messaging availability is independent of voice presence, so it stays in the base feature: the
        // inbox toggle works whether or not push distribution is enabled.
        services.AddScoped<IMessagingAvailabilityService, MessagingAvailabilityService>();

        // Each agent's starred customers, kept on their agent profile like their availability.
        services.AddScoped<IMessagingFavoritesService, MessagingFavoritesService>();

        // Workspace presence lives in the distributed cache: a heartbeat is a fact that expires, and the cache is
        // shared across nodes wherever the deployment has configured it to be.
        services.AddSingleton<IMessagingPresenceTracker, DistributedCacheMessagingPresenceTracker>();

        // The inbound pipeline every channel's receiver hands its messages to.
        services.AddScoped<IMessagingInboundProcessor, MessagingInboundProcessor>();

        AddPictures(services);

        // Resolve the CRM contact behind a contact address, through the address's own channel. The contact content
        // types are read from the content definitions, so contact search works without the Omnichannel Management
        // administration.
        services.AddScoped<IMessagingContactResolver, MessagingContactResolver>();
        services.TryAddScoped<IOmnichannelContactTypeProvider, ContentDefinitionOmnichannelContactTypeProvider>();

        // Real-time messaging notifications over the workspace SignalR hub.
        services.AddScoped<IMessagingRealTimeNotifier, MessagingRealTimeNotifier>();

        // The same notifications on every other admin page, so an agent reading something else still hears about a
        // new message or a conversation handed to them, and the Messaging menu item counts what is waiting.
        services.AddResourceConfiguration<MessagingResourceConfiguration>();
        services.Configure<MvcOptions>(options =>
        {
            options.Filters.Add<MessagingNotificationsFilter>();
        });

        // Receives AI-to-agent handoffs for every enabled messaging channel: moves an escalated automated
        // conversation into a queue-owned human thread in the inbox.
        // The escalation path asks the routing strategy whether a routed queue would push this thread to
        // someone. Without the routed-distribution feature the default selects nobody, so the thread is pooled,
        // which is the behaviour that tenant configured.
        services.TryAddScoped<IMessagingRoutingStrategy, NoMessagingRoutingStrategy>();
        services.AddScoped<IOmnichannelHandoffService, MessagingAgentHandoffService>();

        // Storage schema + indexes.
        // The workspace stores its catalog documents in a dedicated YesSql collection. Registering it makes
        // OrchardCore initialize the collection's "{prefix}_Document" table for the tenant.
        services.Configure<StoreCollectionOptions>(options => options.Collections.Add(MessagingStorage.CollectionName));

        services.AddIndexProvider<MessagingConversationIndexProvider>();
        services.AddIndexProvider<MessageTemplateIndexProvider>();
        services.AddIndexProvider<MessagingBroadcastIndexProvider>();
        services.AddIndexProvider<MessagingOutboxIndexProvider>();
        services.AddDataMigration<MessagingMigrations>();

        // Where a number's messages go used to be saved on the number; it moves onto an entry point for its channel.
        services.AddDataMigration<MessagingEntryPointMigrations>();

        // Background fan-out for queued broadcasts, and the retry pass for outbound messages a provider refused.
        services.AddScoped<IMessagingOutbox, MessagingOutbox>();
        services.AddScoped<MessagingHeldBulkMailCheck>();
        AddJobs(services);

        // Admin surfaces. Where a number's messages go is set on the inbound entry point that answers it, which this
        // adds the messaging settings to.
        // Endpoints of every messaging channel are stored in their channel's normalized form, so inbound traffic matches them.
        // The channel-endpoint handler of the Omnichannel feature applies it; the workspace only says how.
        services.AddScoped<IChannelEndpointAddressPolicy, MessagingChannelEndpointAddressPolicy>();
        services.AddDisplayDriver<ContactCenterEntryPoint, MessagingEntryPointDisplayDriver>();

        // The agents who text from a number, on the number's messaging card, held to one number per agent per channel.
        services.AddDisplayDriver<OmnichannelChannelEndpoint, MessagingLineEndpointDisplayDriver>();
        services.AddScoped<IChannelEndpointRule, MessagingLineEndpointRule>();
        services.AddDisplayDriver<MessagingConversation, MessagingConversationDisplayDriver>();
        services.AddDisplayDriver<MessageTemplate, MessageTemplateDisplayDriver>();
        services.AddDisplayDriver<MessagingBroadcast, MessagingBroadcastDisplayDriver>();
        services.AddDisplayDriver<BroadcastCreateViewModel, BroadcastCreateDisplayDriver>();
        services.AddNavigationProvider<MessagingAdminMenu>();

        // The workspace page's view assembly, the menu count each user's pages share, and the composer's contact search.
        services
            .AddScoped<MessagingWorkspaceBuilder>()
            .AddSingleton<MessagingAttentionCountCache>()
            .AddScoped<MessagingContactSearch>()
            .AddScoped<MessagingTransferTargets>()
            .AddScoped<MessagingSenderLines>();

        // Permissions.
        services.AddPermissionProvider<MessagingPermissionProvider>();
        services.AddDataMigration<MessagingPermissionMigrations>();

        // Redact contact/service addresses in logs, matching the other telephony modules.
        services.AddRedaction(builder => builder.SetRedactor<ErasingRedactor>(LogDataClassifications.AddressSet));
    }

    // The work that runs once per site.
    private static void AddJobs(IServiceCollection services)
    {
        services.AddJob<MessagingFirstResponseSlaJob>(MessagingFirstResponseSlaJob.Name, MessagingFirstResponseSlaJob.Describe)
            .ReplaceBackgroundTask(MessagingFirstResponseSlaJob.Name, "CrestApps.OrchardCore.Omnichannel.Messaging.BackgroundTasks.MessagingFirstResponseSlaBackgroundTask");

        services.AddJob<MessagingBroadcastJob>(MessagingBroadcastJob.Name, MessagingBroadcastJob.Describe)
            .ReplaceBackgroundTask(MessagingBroadcastJob.Name, "CrestApps.OrchardCore.Omnichannel.Messaging.BackgroundTasks.MessagingBroadcastBackgroundTask");
        services.AddJob<MessagingOutboxJob>(MessagingOutboxJob.Name, MessagingOutboxJob.Describe)
            .ReplaceBackgroundTask(MessagingOutboxJob.Name, "CrestApps.OrchardCore.Omnichannel.Messaging.BackgroundTasks.MessagingOutboxBackgroundTask");
    }

    private static void AddPictures(IServiceCollection services)
    {
        // Pictures. They are kept encrypted in the tenant's own application data rather than the public media
        // library, copied in from the provider when a message arrives, shown to agents through an action that
        // checks the conversation, and handed to the provider for an outbound message as a signed, expiring link.
        services.AddSingleton<IMessagingAttachmentStore>(serviceProvider =>
        {
            var shellOptions = serviceProvider.GetRequiredService<IOptions<ShellOptions>>().Value;
            var shellSettings = serviceProvider.GetRequiredService<ShellSettings>();
            var path = Path.Combine(
                shellOptions.ShellsApplicationDataPath,
                shellOptions.ShellsContainerName,
                shellSettings.Name,
                LocalEncryptedMessagingAttachmentStore.FolderName);

            return new LocalEncryptedMessagingAttachmentStore(
                new FileSystemStore(path, serviceProvider.GetRequiredService<ILogger<FileSystemStore>>()),
                serviceProvider.GetRequiredService<IDataProtectionProvider>());
        });
        services.AddHttpContextAccessor();
        services.AddSignedLinks();
        services.AddScoped<MessagingAttachmentLinks>();
        services.AddScoped<MessagingAttachmentUploads>();
        services.AddScoped<IMessagingAttachmentUrlProvider>(serviceProvider => serviceProvider.GetRequiredService<MessagingAttachmentLinks>());
        services.AddScoped<IMessagingInboundMediaIngestor, MessagingInboundMediaIngestor>();
        // Media addresses come from provider webhooks and redirect to the provider's storage, so the client follows
        // redirects, and every hop is checked at connect: none reaches the site's own network.
        services.AddHttpClient(MessagingInboundMediaIngestor.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(30))
            .ConfigurePrimaryHttpMessageHandler(serviceProvider => EgressNetwork.CreateHandler(
                serviceProvider.GetService<IHostEnvironment>()?.IsDevelopment() == true,
                allowPrivateNetwork: false,
                allowRedirects: true, EgressNetwork.GetProxy(serviceProvider)));
    }

    public override void Configure(IApplicationBuilder app, IEndpointRouteBuilder routes, IServiceProvider serviceProvider)
    {
        routes.MapHub<MessagingHub>(SignalRHubRoutes.GetHubPath<MessagingHub>());
        routes.AddMessagingAttachmentEndpoint();
    }
}
