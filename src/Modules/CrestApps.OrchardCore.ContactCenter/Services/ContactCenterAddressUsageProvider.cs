using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using OrchardCore.Settings;

namespace CrestApps.OrchardCore.ContactCenter.Services;

/// <summary>
/// What the contact center keeps of one of the business's addresses: the entry points that answer it, the queues whose
/// inbound calls come in on it, the default phone or text address settings that name it, and the agents who dial out
/// from it. Entry points and queues are read only while their features are on.
/// </summary>
internal sealed class ContactCenterAddressUsageProvider : IOmnichannelAddressUsageProvider
{
    private readonly ISiteService _siteService;
    private readonly IContactCenterEntryPointManager _entryPointManager;
    private readonly IActivityQueueManager _queueManager;

    // Managers for disabled features are absent from the tenant's service collection.
    public ContactCenterAddressUsageProvider(
        ISiteService siteService,
        IEnumerable<IContactCenterEntryPointManager> entryPointManagers,
        IEnumerable<IActivityQueueManager> queueManagers)
    {
        _siteService = siteService;
        _entryPointManager = entryPointManagers.LastOrDefault();
        _queueManager = queueManagers.LastOrDefault();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<string>> GetUsesAsync(OmnichannelChannelEndpoint address, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(address);

        var uses = new List<string>();

        if (_entryPointManager is { } entryPoints)
        {
            foreach (var entryPoint in await entryPoints.GetAllAsync(cancellationToken))
            {
                if (entryPoint?.AddressIds?.Contains(address.ItemId, StringComparer.Ordinal) == true)
                {
                    uses.Add($"the entry point '{entryPoint.Name}'");
                }
            }
        }

        if (_queueManager is { } queues)
        {
            foreach (var queue in await queues.GetAllAsync(cancellationToken))
            {
                if (string.Equals(queue?.InboundChannelEndpointId, address.ItemId, StringComparison.Ordinal))
                {
                    uses.Add($"the queue '{queue.Name}'");
                }
            }
        }

        var defaults = (await _siteService.GetSiteSettingsAsync())?.GetOrCreate<ContactCenterDefaultAddressSettings>() ?? new ContactCenterDefaultAddressSettings();

        if (string.Equals(defaults.DefaultPhoneAddressId, address.ItemId, StringComparison.Ordinal))
        {
            uses.Add("the contact center's default phone address");
        }

        if (string.Equals(defaults.DefaultSmsAddressId, address.ItemId, StringComparison.Ordinal))
        {
            uses.Add("the contact center's default text address");
        }

        var lineAgents = ChannelEndpointOutboundLineResolver.GetUserIds(address).Count;

        if (lineAgents > 0)
        {
            uses.Add($"{lineAgents} agents who dial out from it");
        }

        return uses;
    }
}
