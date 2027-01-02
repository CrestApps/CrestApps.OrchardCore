using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.BackgroundTasks;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Attachments;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Outreach;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services.Routing;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Services.Routers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Drivers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Endpoints;
using CrestApps.OrchardCore.Omnichannel.Messaging.Filters;
using CrestApps.OrchardCore.Omnichannel.Messaging.Handlers;
using CrestApps.OrchardCore.Omnichannel.Messaging.Hubs;
using CrestApps.OrchardCore.Omnichannel.Messaging.Indexes;
using CrestApps.OrchardCore.Omnichannel.Messaging.Migrations;
using CrestApps.OrchardCore.Omnichannel.Messaging.Notifications;
using CrestApps.OrchardCore.Omnichannel.Messaging.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.Omnichannel.Messaging;

/// <summary>
/// Registers the broadcasts: one message to many people.
/// </summary>
internal static class BroadcastServiceCollectionExtensions
{
    /// <summary>
    /// Adds the catalog of the broadcasts and what sends them.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddMessagingBroadcasts(this IServiceCollection services)
    {
        // Broadcast catalog + fan-out.
        services
            .AddScoped<IMessagingBroadcastStore, MessagingBroadcastStore>()
            .AddScoped<IMessagingBroadcastManager, MessagingBroadcastManager>()
            .AddScoped<MessagingBroadcastRuns>()
            .AddScoped<IMessagingBroadcastService, MessagingBroadcastService>()
            .AddScoped<ICatalogEntryHandler<MessagingBroadcast>, MessagingBroadcastHandler>();

        // Broadcasts are sent by the outreach engine: their recipient list is the audience, the messaging channels are
        // the sender, the engine skips recipients who opted out of the channel, and the run's progress is copied back onto the broadcast.
        services
            .AddOutreachAudienceSource<MessagingBroadcastAudienceSource>()
            .AddOutreachChannelSender<MessagingOutreachChannelSender>()
            .AddOutreachRunObserver<MessagingBroadcastRunObserver>();

        return services;
    }
}
