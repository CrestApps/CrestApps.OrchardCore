using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.OutboundRules;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers what the Contact Center adds to the outbound rules.
/// </summary>
public static class ContactCenterOutboundRulesServiceCollectionExtensions
{
    /// <summary>
    /// Registers the ways calls in progress go to another number.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static IServiceCollection AddContactCenterTransferRules(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<ContactCenterTransferLegs>();

        return services
            .AddOutboundCallerIdSource<OwnNumberCallerIdSource>()
            .AddOutboundSource(ContactCenterOutboundSources.Transfer, source =>
            {
                source.Technology = OutboundTechnology.HumanDialed;
                source.DefaultPurpose = ConsentPurposes.ServiceTransfer;
                source.PermittedPurposes.Add(ConsentPurposes.ServiceTransfer);
            })
            .AddOutboundSource(ContactCenterOutboundSources.MenuTransfer, source =>
            {
                // The person on the line chose it in the menu, and nobody is dialed who didn't agree to take calls.
                source.Technology = OutboundTechnology.HumanDialed;
                source.DefaultPurpose = ConsentPurposes.ServiceTransfer;
                source.PermittedPurposes.Add(ConsentPurposes.ServiceTransfer);
            })
            .AddOutboundSource(ContactCenterOutboundSources.Supervision, source =>
            {
                source.Technology = OutboundTechnology.HumanDialed;
                source.DefaultPurpose = ConsentPurposes.ServiceTransfer;
                source.PermittedPurposes.Add(ConsentPurposes.ServiceTransfer);
            });
    }

    /// <summary>
    /// Registers the dialer's calls and the campaign's own rules.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static IServiceCollection AddContactCenterDialerRules(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<DialerProfileReader>();
        services.TryAddScoped<IDialerCampaignAnswerReader, DialerCampaignAnswerReader>();

        return services
            .AddOutboundRule<CampaignAttemptsRule>()
            .AddOutboundRule<AbandonmentRule>()
            .AddOutboundFactSource<CampaignAttemptsFactSource>()
            .AddOutboundFactSource<AbandonmentFactSource>()
            .AddOutboundSource(ContactCenterOutboundSources.PreviewDial, source => source.Technology = OutboundTechnology.HumanDialed)
            .AddOutboundSource(ContactCenterOutboundSources.PacedDial, source => source.Technology = OutboundTechnology.AutomatedDialing)
            .AddOutboundSource(ContactCenterOutboundSources.Callback, source =>
            {
                source.Technology = OutboundTechnology.HumanDialed;
                source.DefaultPurpose = ConsentPurposes.RequestedCallback;
                source.PermittedPurposes.Add(ConsentPurposes.RequestedCallback);
            });
    }
}
