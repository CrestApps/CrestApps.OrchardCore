using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Email.Services;
using Microsoft.Extensions.Logging;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Email.Push;

/// <summary>
/// Checks Microsoft Graph change notifications: each must name a subscription of one of the addresses and carry the
/// client state the site gave that subscription. The ones that do only ask for a read of their address.
/// </summary>
public sealed class MicrosoftGraphNotifications
{
    private readonly ICatalog<EmailMailboxSyncState> _syncStates;
    private readonly IEmailSecretProtector _secretProtector;
    private readonly ILogger _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="MicrosoftGraphNotifications"/> class.
    /// </summary>
    /// <param name="syncStates">The mailbox states, with the subscriptions.</param>
    /// <param name="secretProtector">The protector the client states are read with.</param>
    /// <param name="logger">The logger.</param>
    public MicrosoftGraphNotifications(ICatalog<EmailMailboxSyncState> syncStates, IEmailSecretProtector secretProtector, ILogger<MicrosoftGraphNotifications> logger)
    {
        _syncStates = syncStates;
        _secretProtector = secretProtector;
        _logger = logger;
    }

    /// <summary>
    /// Finds the addresses a notification asks to read.
    /// </summary>
    /// <param name="body">The notification's JSON body.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>The identifiers of the addresses whose notifications are genuine, each once.</returns>
    public async Task<IReadOnlyList<string>> ValidateAsync(string body, CancellationToken cancellationToken = default)
    {
        var notifications = new List<(string SubscriptionId, string ClientState)>();

        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);

            if (document.RootElement.TryGetProperty("value", out var items) && items.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in items.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Object
                        && item.TryGetProperty("subscriptionId", out var subscription) && subscription.ValueKind == JsonValueKind.String
                        && item.TryGetProperty("clientState", out var clientState) && clientState.ValueKind == JsonValueKind.String)
                    {
                        notifications.Add((subscription.GetString(), clientState.GetString()));
                    }
                }
            }
        }
        catch (JsonException)
        {
            _logger.LogWarning("A Microsoft Graph notification that is not JSON was ignored.");

            return [];
        }

        if (notifications.Count == 0)
        {
            return [];
        }

        var states = await _syncStates.GetAllAsync(cancellationToken);
        var addresses = new List<string>();
        var forged = 0;

        foreach (var (subscriptionId, clientState) in notifications)
        {
            var state = states.FirstOrDefault(candidate => !string.IsNullOrEmpty(candidate.SubscriptionId) && string.Equals(candidate.SubscriptionId, subscriptionId, StringComparison.Ordinal));
            var secret = state is null ? null : _secretProtector.Unprotect(state.SubscriptionSecret);

            if (string.IsNullOrEmpty(secret) || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(clientState ?? string.Empty)))
            {
                forged++;

                continue;
            }

            if (!addresses.Contains(state.ItemId, StringComparer.Ordinal))
            {
                addresses.Add(state.ItemId);
            }
        }

        if (forged > 0)
        {
            // Nothing a forged notification says is read: it names no subscription of ours, or the wrong client state.
            _logger.LogWarning("{Count} Microsoft Graph notification(s) with an unknown subscription or a wrong client state were ignored.", forged);
        }

        return addresses;
    }
}
