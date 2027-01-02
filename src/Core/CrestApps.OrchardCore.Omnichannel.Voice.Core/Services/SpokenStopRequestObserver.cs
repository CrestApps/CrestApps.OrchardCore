using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.OrchardCore.Consent;
using CrestApps.OrchardCore.Consent.StopRequests;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Voice.Models;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Omnichannel.Voice.Services;

/// <summary>
/// Reads what the person said on an automated call for a request to stop, when the assistant's part of it ends. The
/// assistant records one it understood itself, during the call; this catches the one it missed.
/// </summary>
public sealed class SpokenStopRequestObserver : IAutomatedVoiceCallObserver
{
    private readonly StopRequestIntake _intake;
    private readonly IOmnichannelActivityStore _activities;
    private readonly IAIChatSessionPromptStore _prompts;

    /// <summary>
    /// Initializes a new instance of the <see cref="SpokenStopRequestObserver"/> class.
    /// </summary>
    /// <param name="intake">Records a stop, or keeps it for a person to read.</param>
    /// <param name="activities">The activities, for the person who was called.</param>
    /// <param name="prompts">The transcript.</param>
    public SpokenStopRequestObserver(
        StopRequestIntake intake,
        IOmnichannelActivityStore activities,
        IAIChatSessionPromptStore prompts)
    {
        _intake = intake;
        _activities = activities;
        _prompts = prompts;
    }

    /// <inheritdoc/>
    public async Task ObserveAsync(AutomatedVoiceCallObservation observation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(observation);

        if (observation.Kind != AutomatedVoiceCallObservationKind.ConversationEnded
            || await _activities.FindByIdAsync(observation.ActivityItemId, cancellationToken) is not { } activity
            || string.IsNullOrEmpty(activity.AISessionId)
            || activity.TryGet<VoicemailReached>(out _))
        {
            return;
        }

        foreach (var prompt in await _prompts.GetPromptsAsync(activity.AISessionId))
        {
            if (prompt.Role != ChatRole.User || prompt.IsGeneratedPrompt)
            {
                continue;
            }

            await _intake.HearAsync(new StopRequest
            {
                Channel = ConsentChannels.Phone,
                Address = activity.PreferredDestination,
                Text = prompt.Content,
                ContactKind = ConsentContactKinds.Contact,
                ContactId = activity.ContactContentItemId,
                ReceivedUtc = prompt.CreatedUtc,
            }, cancellationToken);
        }
    }
}
