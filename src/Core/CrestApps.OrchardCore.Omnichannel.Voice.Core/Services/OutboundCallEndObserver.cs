using CrestApps.Core;
using CrestApps.Core.AI;
using CrestApps.Core.AI.Chat;
using CrestApps.OrchardCore.ContactCenter;
using CrestApps.OrchardCore.ContactCenter.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Voice.Models;
using CrestApps.OrchardCore.OutboundRules.Services;
using Microsoft.Extensions.AI;

namespace CrestApps.OrchardCore.Omnichannel.Voice.Services;

/// <summary>
/// Tells the outbound rules that an automated call ended, so a duty the call didn't meet stands in its decision.
/// </summary>
public sealed class OutboundCallEndObserver : IAutomatedVoiceCallObserver
{
    private readonly IOmnichannelActivityStore _activities;
    private readonly IAIChatSessionPromptStore _prompts;
    private readonly IOutboundObligationReporter _obligations;

    /// <summary>
    /// Initializes a new instance of the <see cref="OutboundCallEndObserver"/> class.
    /// </summary>
    /// <param name="activities">Finds the call's activity.</param>
    /// <param name="prompts">Finds what was said.</param>
    /// <param name="obligations">Is told that the call ended.</param>
    public OutboundCallEndObserver(
        IOmnichannelActivityStore activities,
        IAIChatSessionPromptStore prompts,
        IOutboundObligationReporter obligations)
    {
        _activities = activities;
        _prompts = prompts;
        _obligations = obligations;
    }

    /// <inheritdoc/>
    public async Task ObserveAsync(AutomatedVoiceCallObservation observation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(observation);

        if (observation.Kind != AutomatedVoiceCallObservationKind.ConversationEnded ||
            await _activities.FindByIdAsync(observation.ActivityItemId, cancellationToken) is not { } activity ||
            !activity.TryGet<OutboundCallDuties>(out var duties))
        {
            return;
        }

        // The assistant speaks only once somebody, or a machine, answered.
        var wasAnswered = !string.IsNullOrEmpty(activity.AISessionId) &&
            (await _prompts.GetPromptsAsync(activity.AISessionId)).Any(prompt => prompt.Role == ChatRole.Assistant);

        await _obligations.ReportEndedAsync(duties.AttemptKey, wasAnswered, cancellationToken);
    }
}
