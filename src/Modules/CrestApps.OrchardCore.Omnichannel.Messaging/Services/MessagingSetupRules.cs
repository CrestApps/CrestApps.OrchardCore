using CrestApps.Core;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Channels;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Messaging.Models;
using OrchardCore.Environment.Shell;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Services;

/// <summary>
/// The rules of the messaging cards on an entry point and on one of the business's addresses: how a texting or e-mail
/// entry point hands out conversations (routed only while Routed Distribution is on) and its auto-replies, and which
/// agents text from an address on every messaging channel it has. The cards and the messaging setup AI tools apply them
/// here; that an agent texts from one address per channel is checked by <see cref="MessagingLineEndpointRule"/> when
/// the address is saved.
/// </summary>
internal static class MessagingSetupRules
{
    /// <summary>
    /// Whether the Routed Distribution feature is on.
    /// </summary>
    public static async Task<bool> IsRoutedDistributionEnabledAsync(IShellFeaturesManager shellFeaturesManager)
    {
        var features = await shellFeaturesManager.GetEnabledFeaturesAsync();

        return features.Any(feature => string.Equals(feature.Id, MessagingConstants.Feature.RoutedDistribution, StringComparison.Ordinal));
    }

    /// <summary>
    /// Writes an entry point's messaging settings. Routed distribution falls back to the shared pool while Routed
    /// Distribution is off.
    /// </summary>
    public static void ApplyEntryPointSettings(
        ContactCenterEntryPoint entryPoint,
        ConversationDistributionMode distributionMode,
        bool routedDistributionEnabled,
        string autoReplyMessage,
        string closedAutoReplyMessage)
    {
        ArgumentNullException.ThrowIfNull(entryPoint);

        if (distributionMode == ConversationDistributionMode.Routed && !routedDistributionEnabled)
        {
            distributionMode = ConversationDistributionMode.SharedPool;
        }

        entryPoint.Put(new MessagingEntryPointSettings
        {
            DistributionMode = distributionMode,
            AutoReplyMessage = string.IsNullOrWhiteSpace(autoReplyMessage) ? null : autoReplyMessage.Trim(),
            ClosedAutoReplyMessage = string.IsNullOrWhiteSpace(closedAutoReplyMessage) ? null : closedAutoReplyMessage.Trim(),
        });
    }

    /// <summary>
    /// The messaging channels an address serves: those it has the capability of, or whose capability is for its type.
    /// </summary>
    public static List<string> GetMessagingCapabilities(OmnichannelChannelEndpoint endpoint, IMessagingChannelResolver channelResolver, OmnichannelAddressOptions addressOptions)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        var addressType = endpoint.GetAddressType();

        return channelResolver.GetAll()
            .Select(channel => channel.Name)
            .Where(name => endpoint.HasCapability(name) ||
                (addressOptions.Capabilities.TryGetValue(name, out var capability) &&
                    string.Equals(capability.AddressType, addressType, StringComparison.OrdinalIgnoreCase)))
            .ToList();
    }

    /// <summary>
    /// Sets the agents who text from the address, on every messaging channel it has.
    /// </summary>
    public static void ApplyTextingAgents(OmnichannelChannelEndpoint endpoint, IEnumerable<string> userIds)
    {
        ArgumentNullException.ThrowIfNull(endpoint);

        endpoint.Put(new MessagingLineSettings
        {
            UserIds = (userIds ?? [])
                .Where(userId => !string.IsNullOrWhiteSpace(userId))
                .Select(userId => userId.Trim())
                .Distinct(StringComparer.Ordinal)
                .ToList(),
        });
    }
}
