using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.OutboundRules.Core.Models;
using CrestApps.OrchardCore.PhoneNumbers;

namespace CrestApps.OrchardCore.OutboundRules.ViewModels;

/// <summary>
/// Says what the rules are asked about a way to contact somebody.
/// </summary>
internal static class OutboundContactWayExtensions
{
    /// <summary>
    /// Returns the question about a number.
    /// </summary>
    /// <param name="way">How the person is contacted.</param>
    /// <param name="number">The number.</param>
    /// <param name="callerId">The number the person sees, or none.</param>
    /// <param name="purpose">Why the person is contacted.</param>
    public static OutboundNumberCheckRequest CreateCheck(this OutboundContactWay way, PhoneNumber number, PhoneNumber callerId, string purpose)
        => new()
        {
            Number = number,
            CallerId = callerId,
            Channel = way is OutboundContactWay.TextByPerson or OutboundContactWay.AutomatedText ? ConsentChannels.Sms : ConsentChannels.Phone,
            Purpose = purpose,
            Technology = way switch
            {
                OutboundContactWay.CallByDialer => OutboundTechnology.AutomatedDialing,
                OutboundContactWay.CallByAI => OutboundTechnology.AutomatedDialing | OutboundTechnology.ArtificialVoice | OutboundTechnology.AIConversation,
                OutboundContactWay.AutomatedText => OutboundTechnology.AutomatedDialing,
                _ => OutboundTechnology.HumanDialed,
            },
        };
}
