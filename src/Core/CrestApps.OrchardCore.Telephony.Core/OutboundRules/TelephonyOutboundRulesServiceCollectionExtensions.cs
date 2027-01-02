using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.Telephony;
using CrestApps.OrchardCore.Telephony.Core.OutboundRules;
using OrchardCore.Localization;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>
/// Registers what Telephony adds to the outbound rules.
/// </summary>
public static class TelephonyOutboundRulesServiceCollectionExtensions
{
    /// <summary>
    /// Registers the destination rule and the soft phone's ways to call.
    /// </summary>
    /// <param name="services">The service collection.</param>
    public static IServiceCollection AddTelephonyOutboundRules(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        return services
            .AddOutboundRule<DestinationRule>()
            .AddOutboundFactSource<DestinationFactSource>()
            .AddOutboundRule<CallScreenersRule>()
            .AddOutboundFactSource<CallScreenersFactSource>()
            .AddOutboundSource(TelephonyOutboundSources.SoftPhone, source =>
            {
                source.DisplayName = LocalizationSource.Create("Call from the soft phone", typeof(TelephonyOutboundSources));
                source.Technology = OutboundTechnology.HumanDialed;
                source.UsesHandDialedPurpose = true;
            })
            .AddOutboundSource(TelephonyOutboundSources.SoftPhoneTransfer, source =>
            {
                source.DisplayName = LocalizationSource.Create("Transfer from the soft phone", typeof(TelephonyOutboundSources));
                source.Technology = OutboundTechnology.HumanDialed;
                source.DefaultPurpose = ConsentPurposes.ServiceTransfer;
                source.PermittedPurposes.Add(ConsentPurposes.ServiceTransfer);
            })
            .AddOutboundSource(TelephonyOutboundSources.AudioTest, source =>
            {
                source.DisplayName = LocalizationSource.Create("Audio test of the soft phone", typeof(TelephonyOutboundSources));
                source.Technology = OutboundTechnology.HumanDialed;
                source.DefaultPurpose = ConsentPurposes.Transactional;
                source.PermittedPurposes.Add(ConsentPurposes.Transactional);
            });
    }
}
