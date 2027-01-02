using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email;
using CrestApps.OrchardCore.Tickets.Email.Models;

namespace CrestApps.OrchardCore.Tickets.Email.Services;

/// <summary>
/// Finds the desk an inbound e-mail was sent to, by the address mapped to it.
/// </summary>
public sealed class TicketEmailDesks
{
    private readonly ICatalog<TicketEmailAddress> _mappings;
    private readonly IOmnichannelChannelEndpointManager _endpoints;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketEmailDesks"/> class.
    /// </summary>
    /// <param name="mappings">The addresses mapped to desks.</param>
    /// <param name="endpoints">The e-mail addresses of the site.</param>
    public TicketEmailDesks(
        ICatalog<TicketEmailAddress> mappings,
        IOmnichannelChannelEndpointManager endpoints)
    {
        _mappings = mappings;
        _endpoints = endpoints;
    }

    /// <summary>
    /// Finds the address an inbound e-mail was sent to and its enabled desk mapping.
    /// </summary>
    /// <param name="message">The e-mail.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The address and its mapping, or <see langword="null"/> when the e-mail isn't a desk's.</returns>
    public async Task<(OmnichannelChannelEndpoint Endpoint, TicketEmailAddress Mapping)?> FindAsync(OmnichannelMessage message, CancellationToken cancellationToken = default)
    {
        if (message is null || !message.IsInbound || !string.Equals(message.Channel, EmailChannelConstants.ChannelName, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var endpoint = await _endpoints.GetByServiceAddressAsync(EmailChannelConstants.ChannelName, message.ServiceAddress, cancellationToken);
        var mapping = endpoint is null
            ? null
            : (await _mappings.GetAllAsync(cancellationToken)).FirstOrDefault(candidate => candidate.Enabled && string.Equals(candidate.AddressId, endpoint.ItemId, StringComparison.Ordinal));

        return mapping is null ? null : (endpoint, mapping);
    }
}
