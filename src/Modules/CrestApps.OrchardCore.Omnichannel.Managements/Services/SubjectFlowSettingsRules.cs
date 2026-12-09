using CrestApps.OrchardCore.Omnichannel.Core.Models;
using Microsoft.Extensions.Localization;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// The rules of a subject's flow settings, as the subject part's settings editor saves them: an inbound subject needs a
/// channel, and an address when it is automated; an outbound subject is worked by hand, so it keeps no interaction
/// type, channel or address of its own (the activity load sets them). The settings editor and the
/// <c>saveSubjectFlowSettings</c> AI tool build the settings here.
/// </summary>
internal sealed class SubjectFlowSettingsRules
{
    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="SubjectFlowSettingsRules"/> class.
    /// </summary>
    /// <param name="stringLocalizer">The string localizer.</param>
    public SubjectFlowSettingsRules(IStringLocalizer<SubjectFlowSettingsRules> stringLocalizer)
    {
        S = stringLocalizer;
    }

    /// <summary>
    /// Builds the settings to store and the values that are refused.
    /// </summary>
    /// <param name="direction">Whether the subject is worked inbound or outbound.</param>
    /// <param name="interactionType">Manual or automated, for an inbound subject.</param>
    /// <param name="channel">The channel of an inbound subject.</param>
    /// <param name="channelEndpointId">The address of an inbound subject.</param>
    /// <param name="defaultCampaignId">The campaign its activities take when none is given.</param>
    /// <param name="requireDisposition">Whether an activity of the subject is completed only with a disposition.</param>
    /// <returns>The settings, and the refused fields by the editor's field names.</returns>
    public (OmnichannelSubjectPartSettings Settings, IReadOnlyList<(string Field, LocalizedString Message)> Errors) Build(
        SubjectDirection direction,
        ActivityInteractionType interactionType,
        string channel,
        string channelEndpointId,
        string defaultCampaignId,
        bool requireDisposition)
    {
        var errors = new List<(string, LocalizedString)>();

        if (direction == SubjectDirection.Inbound)
        {
            if (string.IsNullOrWhiteSpace(channel))
            {
                errors.Add((nameof(OmnichannelSubjectPartSettings.Channel), S["A channel is required for inbound subjects."]));
            }

            if (interactionType == ActivityInteractionType.Automated && string.IsNullOrWhiteSpace(channelEndpointId))
            {
                errors.Add((nameof(OmnichannelSubjectPartSettings.ChannelEndpointId), S["An address is required for automated inbound subjects."]));
            }
        }

        var settings = new OmnichannelSubjectPartSettings
        {
            Direction = direction,
            InteractionType = direction == SubjectDirection.Inbound ? interactionType : ActivityInteractionType.Manual,
            Channel = direction == SubjectDirection.Inbound ? channel : null,
            ChannelEndpointId = direction == SubjectDirection.Inbound ? channelEndpointId : null,
            DefaultCampaignId = defaultCampaignId,
            RequireDisposition = requireDisposition,
        };

        return (settings, errors);
    }
}
