using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules;
using CrestApps.OrchardCore.OutboundRules.Models;

namespace CrestApps.OrchardCore.ContactCenter.Core.OutboundRules;

internal static class CampaignRules
{
    public static bool AppliesTo(OutboundContactRequest request)
        => string.Equals(request.Channel, ConsentChannels.Phone, StringComparison.OrdinalIgnoreCase) &&
            (!string.IsNullOrEmpty(request.DialerProfileId) || request.Technology.IsAutomated());
}
