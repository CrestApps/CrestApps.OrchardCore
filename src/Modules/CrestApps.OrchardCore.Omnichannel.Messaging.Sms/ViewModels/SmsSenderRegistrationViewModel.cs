using CrestApps.OrchardCore.OutboundRules.Facts;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Sms.ViewModels;

/// <summary>
/// The fields that say how a number is registered with the carriers for texts.
/// </summary>
public class SmsSenderRegistrationViewModel
{
    /// <summary>
    /// Gets or sets the state, or <see langword="null"/> when it isn't known.
    /// </summary>
    public SenderRegistrationState? State { get; set; }

    /// <summary>
    /// Gets or sets the id of the registered campaign.
    /// </summary>
    public string CampaignId { get; set; }

    /// <summary>
    /// Gets or sets the states to pick from.
    /// </summary>
    [BindNever]
    public IList<SelectListItem> States { get; set; } = [];
}
