using System.Text.Json;
using CrestApps.Core;
using CrestApps.OrchardCore.Emails;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;

/// <summary>
/// Reads Gmail push notifications (Pub/Sub push messages): each names a mailbox, which must be one of the addresses that
/// receive their mail from Gmail and are signed in with it. The call itself was checked against the site's webhook key.
/// The ones that match only ask for a read of their address.
/// </summary>
public sealed class GmailPushNotifications
{
    private readonly IOmnichannelChannelEndpointManager _endpointManager;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="GmailPushNotifications"/> class.
    /// </summary>
    /// <param name="endpointManager">The business's addresses.</param>
    /// <param name="logger">The logger.</param>
    public GmailPushNotifications(IOmnichannelChannelEndpointManager endpointManager, ILogger<GmailPushNotifications> logger)
    {
        _endpointManager = endpointManager;
        _logger = logger;
    }

    /// <summary>
    /// Finds the address a push names.
    /// </summary>
    /// <param name="body">The Pub/Sub push body.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The identifiers of the addresses to read.</returns>
    public async Task<IReadOnlyList<string>> ValidateAsync(string body, CancellationToken cancellationToken = default)
    {
        string mailbox;

        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);

            if (!document.RootElement.TryGetProperty("message", out var message)
                || !message.TryGetProperty("data", out var data)
                || data.ValueKind != JsonValueKind.String)
            {
                return [];
            }

            using var payload = JsonDocument.Parse(Convert.FromBase64String(Pad(data.GetString())));

            mailbox = payload.RootElement.TryGetProperty("emailAddress", out var address) && address.ValueKind == JsonValueKind.String
                ? EmailAddresses.Normalize(address.GetString())
                : null;
        }
        catch (Exception ex) when (ex is JsonException or FormatException)
        {
            _logger.LogWarning("A Gmail push notification that could not be read was ignored.");

            return [];
        }

        if (string.IsNullOrEmpty(mailbox))
        {
            return [];
        }

        var addresses = new List<string>();

        foreach (var endpoint in await _endpointManager.GetAllAsync(cancellationToken))
        {
            if (endpoint.HasCapability(OmnichannelConstants.Channels.Email)
                && endpoint.TryGet<EmailAddressSettings>(out var settings)
                && settings.InboundMode == EmailInboundMode.Gmail
                && settings.OAuth is { IsConnected: true } connection
                && string.Equals(EmailAddresses.Normalize(connection.Account), mailbox, StringComparison.Ordinal))
            {
                addresses.Add(endpoint.ItemId);
            }
        }

        if (addresses.Count == 0)
        {
            _logger.LogWarning("A Gmail push notification named a mailbox none of the addresses receives from and was ignored.");
        }

        return addresses;
    }

    // Pub/Sub encodes the data in standard base64; a sender that drops the padding is read too.
    private static string Pad(string value)
    {
        var text = (value ?? string.Empty).Replace('-', '+').Replace('_', '/');

        return (text.Length % 4) switch
        {
            2 => text + "==",
            3 => text + "=",
            _ => text,
        };
    }
}
