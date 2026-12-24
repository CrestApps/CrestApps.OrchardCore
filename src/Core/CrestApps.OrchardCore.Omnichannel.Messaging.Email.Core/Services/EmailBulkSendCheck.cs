using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Transports;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;

/// <summary>
/// Refuses bulk mail from an address whose transport can't add the <c>List-Unsubscribe</c> and
/// <c>List-Unsubscribe-Post</c> headers, which Gmail and Yahoo require of bulk senders: an address that sends through the
/// site's Email settings drops them.
/// </summary>
public sealed class EmailBulkSendCheck : IBulkSendCheck
{
    private readonly IOmnichannelChannelEndpointManager _endpointManager;
    private readonly IEnumerable<IEmailTransport> _transports;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="EmailBulkSendCheck"/> class.
    /// </summary>
    /// <param name="endpointManager">The business's addresses.</param>
    /// <param name="transports">The transports.</param>
    /// <param name="stringLocalizer">The string localizer.</param>
    public EmailBulkSendCheck(
        IOmnichannelChannelEndpointManager endpointManager,
        IEnumerable<IEmailTransport> transports,
        IStringLocalizer<EmailBulkSendCheck> stringLocalizer)
    {
        _endpointManager = endpointManager;
        _transports = transports;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public async Task<string> CheckAsync(string channel, string serviceAddress, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(channel, OmnichannelConstants.Channels.Email, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var address = EmailAddresses.Normalize(serviceAddress);

        if (address is null || await _endpointManager.GetByServiceAddressAsync(OmnichannelConstants.Channels.Email, address, cancellationToken) is not { } endpoint)
        {
            return null;
        }

        return EmailTransportSelection.Select(_transports, endpoint) is { SupportsHeaders: false }
            ? S["{0} sends through the site's 'Email' settings, which can't add the List-Unsubscribe header that Gmail and Yahoo require of bulk mail. Give the address its own SMTP server under 'Messaging' > 'Email addresses' to send bulk mail from it.", address]
            : null;
    }
}
