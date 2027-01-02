using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;
using CrestApps.OrchardCore.OutboundRules;
using Microsoft.Extensions.DependencyInjection.Extensions;
using OrchardCore.Localization;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers what the CRM tells the outbound rules.
/// </summary>
public static class OmnichannelOutboundRulesServiceCollectionExtensions
{
    /// <summary>
    /// Adds the ways Omnichannel reaches people, where a contact is and the other numbers of the same person.
    /// </summary>
    /// <param name="services">The services.</param>
    public static IServiceCollection AddOmnichannelOutboundRules(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<ActivityOutboundRequests>();

        return services
            .AddLocationEvidenceSource<ContactTimeZoneEvidenceSource>()
            .AddRelatedNumberSource<ContactRelatedNumberSource>()
            .AddOutboundCallerIdSource<ChannelEndpointCallerIdSource>()
            .AddOutboundSource(OmnichannelOutboundSources.AIVoice, source =>
            {
                source.DisplayName = LocalizationSource.Create("Call by the AI agent", typeof(OmnichannelOutboundSources));
                source.Technology = OutboundTechnology.AutomatedDialing | OutboundTechnology.AIConversation | OutboundTechnology.ArtificialVoice;
            })
            .AddOutboundSource(OmnichannelOutboundSources.AIVoiceTransfer, source =>
            {
                source.DisplayName = LocalizationSource.Create("Transfer by the AI agent", typeof(OmnichannelOutboundSources));
                source.Technology = OutboundTechnology.HumanDialed;
                source.DefaultPurpose = ConsentPurposes.ServiceTransfer;
                source.PermittedPurposes.Add(ConsentPurposes.ServiceTransfer);
            })
            .AddOutboundSource(OmnichannelOutboundSources.AIText, source =>
            {
                source.DisplayName = LocalizationSource.Create("Text by the AI agent", typeof(OmnichannelOutboundSources));
                AIText(source);
            })
            .AddOutboundSource(OmnichannelOutboundSources.AITextReminder, source =>
            {
                source.DisplayName = LocalizationSource.Create("Follow-up text by the AI agent", typeof(OmnichannelOutboundSources));
                AIText(source);
            })
            .AddOutboundSource(OmnichannelOutboundSources.AITextReply, source =>
            {
                source.DisplayName = LocalizationSource.Create("Answer by the AI agent", typeof(OmnichannelOutboundSources));
                AIText(source);
                source.DefaultPurpose = ConsentPurposes.ConversationReply;
                source.PermittedPurposes.Add(ConsentPurposes.ConversationReply);
            })
            .AddOutboundSource(OmnichannelOutboundSources.KeywordReply, source =>
            {
                source.DisplayName = LocalizationSource.Create("Confirmation of a keyword", typeof(OmnichannelOutboundSources));
                source.Channel = ConsentChannels.Sms;
                source.Technology = OutboundTechnology.AutomatedDialing;
                source.DefaultPurpose = ConsentPurposes.ComplianceReply;
                source.PermittedPurposes.Add(ConsentPurposes.ComplianceReply);
            });
    }

    private static void AIText(OutboundSource source)
    {
        source.Channel = ConsentChannels.Sms;
        source.Technology = OutboundTechnology.AutomatedDialing | OutboundTechnology.AIConversation;
    }
}
