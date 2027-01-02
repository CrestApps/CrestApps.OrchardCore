using CrestApps.OrchardCore.OutboundRules.Facts;

namespace CrestApps.OrchardCore.Omnichannel.Messaging.Sms.Models;

/// <summary>
/// What an administrator says about how a number is registered with the carriers for texts from an application, for a
/// carrier that can't be asked. It is kept on the number.
/// </summary>
public sealed class SmsSenderRegistration
{
    /// <summary>
    /// Gets or sets the state, or <see langword="null"/> when nobody said.
    /// </summary>
    public SenderRegistrationState? State { get; set; }

    /// <summary>
    /// Gets or sets the id of the registered campaign.
    /// </summary>
    public string CampaignId { get; set; }

    /// <summary>
    /// Gets or sets when the state was entered.
    /// </summary>
    public DateTime? SetUtc { get; set; }
}
