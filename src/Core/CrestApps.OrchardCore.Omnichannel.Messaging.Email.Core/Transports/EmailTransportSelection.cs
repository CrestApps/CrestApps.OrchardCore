using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Transports;

/// <summary>
/// Picks the transport an email address sends through: the one its settings name, or the site's Email settings when
/// they name none.
/// </summary>
public static class EmailTransportSelection
{
    /// <summary>
    /// Returns the name of the transport an address sends through.
    /// </summary>
    /// <param name="endpoint">The address.</param>
    /// <returns>The transport's name.</returns>
    public static string NameOf(OmnichannelChannelEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        var settings = endpoint.TryGet<EmailAddressSettings>(out var stored) ? stored : new EmailAddressSettings();

        return string.IsNullOrWhiteSpace(settings.TransportName) ? EmailChannelConstants.Transports.OrchardCore : settings.TransportName;
    }

    /// <summary>
    /// Returns the transport an address sends through, or <see langword="null"/> when no enabled feature provides it.
    /// </summary>
    /// <param name="transports">The transports.</param>
    /// <param name="endpoint">The address.</param>
    /// <returns>The transport, or <see langword="null"/>.</returns>
    public static IEmailTransport Select(IEnumerable<IEmailTransport> transports, OmnichannelChannelEndpoint endpoint)
    {
        ArgumentNullException.ThrowIfNull(transports);

        var name = NameOf(endpoint);

        return transports.FirstOrDefault(candidate => string.Equals(candidate.Name, name, StringComparison.OrdinalIgnoreCase));
    }
}
