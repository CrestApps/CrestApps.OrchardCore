using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Models;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Sms.OutboundRules;

/// <summary>
/// Says how a number is registered for texts from what an administrator entered on it. A carrier that can be asked
/// answers first.
/// </summary>
public sealed class EndpointSenderRegistrationProvider : ISenderRegistrationProvider
{
    private readonly IOmnichannelChannelEndpointManager _endpoints;

    /// <summary>
    /// Initializes a new instance of the <see cref="EndpointSenderRegistrationProvider"/> class.
    /// </summary>
    /// <param name="endpoints">The site's list of addresses.</param>
    public EndpointSenderRegistrationProvider(IOmnichannelChannelEndpointManager endpoints)
    {
        _endpoints = endpoints;
    }

    /// <inheritdoc/>
    public int Order => 100;

    /// <inheritdoc/>
    public async Task<SenderRegistrationFact> FindAsync(PhoneNumber number, CancellationToken cancellationToken = default)
    {
        if (!number.HasValue)
        {
            return null;
        }

        var endpoint = await _endpoints.GetByServiceAddressAsync(OmnichannelConstants.Channels.Sms, number.Value, cancellationToken);

        return endpoint is not null && endpoint.TryGet<SmsSenderRegistration>(out var registration) && registration.State is SenderRegistrationState state
            ? new SenderRegistrationFact
            {
                State = state,
                CampaignId = registration.CampaignId,
                AsOfUtc = registration.SetUtc ?? default,
            }
            : null;
    }
}
