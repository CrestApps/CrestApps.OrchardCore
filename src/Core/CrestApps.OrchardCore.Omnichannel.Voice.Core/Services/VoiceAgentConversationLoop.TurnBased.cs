using CrestApps.Core.AI.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Voice.Models;
using CrestApps.OrchardCore.Telephony.Services;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Omnichannel.Voice.Services;

public sealed partial class VoiceAgentConversationLoop
{
    // The platform speaks the opening itself, and each answer after it.
    private async Task StartTurnBasedCallAsync(
        VoiceAgentEvent voiceEvent,
        IVoiceAgentMediaProvider media,
        OmnichannelActivity activity,
        (AIProfile Profile, AIChatSession Session) conversation,
        string openingNotice,
        string recordingDisclosure,
        CancellationToken cancellationToken)
    {
        _sessionTracker.BeginTurnBased(activity.ItemId, voiceEvent.OccurredUtc ?? _clock.UtcNow);

        var greeting = await RenderInitialPromptAsync(activity, conversation.Profile, conversation.Session, cancellationToken);

        if (string.IsNullOrWhiteSpace(greeting))
        {
            greeting = S["Hi there, do you have a quick minute?"].Value;
        }

        // Spoken by the platform as part of the opening line, so it is said word for word and before anything else.
        // Stored with the greeting, so the model knows the caller has already been told.
        if (!string.IsNullOrWhiteSpace(openingNotice))
        {
            greeting = openingNotice + " " + greeting.Trim();
        }

        await StorePromptAsync(conversation.Session, ChatRole.Assistant, greeting, cancellationToken);
        var spoken = await SpeakAsync(media, voiceEvent.ProviderCallId, activity, greeting, cancellationToken);

        // The platform says the notice itself here, so the provider accepting the line is what gives it.
        if (spoken)
        {
            await _outboundCalls.ReportOpeningSaidAsync(activity, cancellationToken);
        }

        if (!string.IsNullOrWhiteSpace(recordingDisclosure))
        {
            await ObserveRecordingDisclosureAsync(voiceEvent, recordingDisclosure, spoken ? null : greeting, spoken, _clock.UtcNow);
        }
    }
}
