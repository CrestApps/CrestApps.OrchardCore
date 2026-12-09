using CrestApps.Core;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Messaging.Core.Models;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Services;

/// <summary>
/// What messaging keeps of one of the business's addresses: the agents who text from it, and the routing rules that
/// hand out its conversations.
/// </summary>
internal sealed class MessagingAddressUsageProvider : IOmnichannelAddressUsageProvider
{
    private readonly ICatalogManager<MessagingRoutingRule> _ruleManager;

    // Managers for disabled features are absent from the tenant's service collection.
    public MessagingAddressUsageProvider(
        ICatalogManager<MessagingRoutingRule> ruleManager = null)
    {
        _ruleManager = ruleManager;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetUsesAsync(OmnichannelChannelEndpoint address, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);

        var uses = new List<string>();

        if (address.TryGet<MessagingLineSettings>(out var line) && line.UserIds?.Count > 0)
        {
            uses.Add($"{line.UserIds.Count} agents who text from it");
        }

        if (!string.IsNullOrEmpty(address.Value) && _ruleManager is { } rules)
        {
            foreach (var rule in await rules.GetAllAsync(cancellationToken))
            {
                if (rule.ServiceAddresses?.Contains(address.Value, StringComparer.OrdinalIgnoreCase) == true)
                {
                    uses.Add($"the routing rule '{rule.DisplayText}'");
                }
            }
        }

        return uses;
    }
}
