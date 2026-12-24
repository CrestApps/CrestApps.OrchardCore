using CrestApps.Core;
using CrestApps.OrchardCore.ContactCenter.AI.Access;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Services;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core.Services;
using CrestApps.OrchardCore.Omnichannel.Voice.Models;
using CrestApps.OrchardCore.Omnichannel.Voice.Services;
using Microsoft.Extensions.DependencyInjection;

namespace CrestApps.OrchardCore.ContactCenter.AI;

/// <summary>
/// The kinds of live call a supervisor acts on.
/// </summary>
internal enum LiveCallType
{
    /// <summary>
    /// A Contact Center call an agent is on, named by its interaction.
    /// </summary>
    AgentCall,

    /// <summary>
    /// An agent's own phone call (a number dialed from the keypad, or an extension call), named by its phone-call key.
    /// </summary>
    PhoneCall,

    /// <summary>
    /// A call an AI voice agent is holding, named by its activity.
    /// </summary>
    AICall,
}

/// <summary>
/// A live call a supervisor may act on.
/// </summary>
/// <param name="Type">The kind of call.</param>
/// <param name="Id">The interaction identifier, the phone-call key or the activity identifier.</param>
/// <param name="Activity">The AI call's activity.</param>
/// <param name="AICall">The AI call.</param>
internal sealed record LiveCallTarget(LiveCallType Type, string Id, OmnichannelActivity Activity = null, AILiveCall AICall = null);

/// <summary>
/// Finds the live AI call or the agent a supervision tool acts on. Who may act on it is checked by the rules of the
/// tools (<see cref="LiveAIVoiceCallPolicy"/>, <see cref="SupervisedAgentPolicy"/>), before the tools run.
/// </summary>
internal static class LiveCallTargets
{
    /// <summary>
    /// Finds a live AI voice call.
    /// </summary>
    /// <returns>The call, or the sentence that says why there is none.</returns>
    public static async Task<(LiveCallTarget Target, string Error)> FindAICallAsync(
        IServiceProvider services,
        string activityId,
        CancellationToken cancellationToken)
    {
        var activity = string.IsNullOrEmpty(activityId)
            ? null
            : await services.GetRequiredService<IOmnichannelActivityStore>().FindByIdAsync(activityId, cancellationToken);

        if (!VoiceAgentConversationLoop.IsLiveAICall(activity) ||
            !activity.TryGet<AILiveCall>(out var liveCall))
        {
            return (null, $"No live AI call has the id '{activityId}'. Use listLiveAIVoiceCalls to find it.");
        }

        return (new LiveCallTarget(LiveCallType.AICall, activity.ItemId, activity, liveCall), null);
    }

    /// <summary>
    /// Finds an agent by agent id or user name.
    /// </summary>
    /// <returns>The agent, or <see langword="null"/>.</returns>
    public static async Task<AgentProfile> FindAgentAsync(IServiceProvider services, string agent, CancellationToken cancellationToken)
    {
        var agents = services.GetRequiredService<IAgentProfileManager>();
        var profile = await agents.FindByIdAsync(agent, cancellationToken);

        if (profile is not null)
        {
            return profile;
        }

        var matches = (await agents.GetAllAsync(cancellationToken))
            .Where(candidate => candidate is not null &&
                (string.Equals(candidate.UserName, agent, StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(candidate.UserId, agent, StringComparison.Ordinal)))
            .Take(2)
            .ToList();

        return matches.Count == 1 ? matches[0] : null;
    }
}
