using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.OutboundRules;
using CrestApps.OrchardCore.OutboundRules;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers what the messaging workspace tells the outbound rules.
/// </summary>
public static class MessagingOutboundRulesServiceCollectionExtensions
{
    /// <summary>
    /// Adds the ways the messaging workspace texts people.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddMessagingOutboundRules(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services
            .AddSenderRegistrationProvider<EndpointSenderRegistrationProvider>()
            .AddOutboundSource(MessagingOutboundSources.Reply, source =>
            {
                source.Channel = ConsentChannels.Sms;
                source.Technology = OutboundTechnology.HumanDialed;
                source.UsesHandDialedPurpose = true;
            })
            .AddOutboundSource(MessagingOutboundSources.AutoReply, source =>
            {
                source.Channel = ConsentChannels.Sms;
                source.DefaultPurpose = ConsentPurposes.ConversationReply;
                source.PermittedPurposes.Add(ConsentPurposes.ConversationReply);
            })
            .AddOutboundSource(MessagingOutboundSources.Broadcast, source => source.Channel = ConsentChannels.Sms)
            .AddOutboundSource(MessagingOutboundSources.Automation, source => source.Channel = ConsentChannels.Sms);
    }
}
