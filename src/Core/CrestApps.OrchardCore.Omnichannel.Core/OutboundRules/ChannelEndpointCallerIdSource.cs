using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.OutboundRules.Facts;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.Omnichannel.Core.OutboundRules;

/// <summary>
/// Vouches for the phone numbers in the site's list of addresses: the ones people call and text it at, and the ones it
/// calls and texts from.
/// </summary>
public sealed class ChannelEndpointCallerIdSource : IOutboundCallerIdSource
{
    private readonly IOmnichannelChannelEndpointManager _endpoints;

    /// <summary>
    /// Initializes a new instance of the <see cref="ChannelEndpointCallerIdSource"/> class.
    /// </summary>
    /// <param name="endpoints">The site's list of addresses.</param>
    public ChannelEndpointCallerIdSource(IOmnichannelChannelEndpointManager endpoints)
    {
        _endpoints = endpoints;
    }

    /// <inheritdoc/>
    public async Task<CallerIdAnswer> FindAsync(PhoneNumber number, CancellationToken cancellationToken = default)
    {
        var hasNumbers = false;

        foreach (var endpoint in await _endpoints.GetAllAsync(cancellationToken))
        {
            if (!string.Equals(endpoint.GetAddressType(), OmnichannelAddressTypes.PhoneNumber, StringComparison.OrdinalIgnoreCase) ||
                !PhoneNumber.TryFromE164(endpoint.Value?.Trim(), out var own))
            {
                continue;
            }

            if (own == number)
            {
                return new CallerIdAnswer(CallerIdOwnership.Owned, CanBeCalledBack: true);
            }

            hasNumbers = true;
        }

        return hasNumbers ? new CallerIdAnswer(CallerIdOwnership.NotOwned, CanBeCalledBack: false) : null;
    }
}
