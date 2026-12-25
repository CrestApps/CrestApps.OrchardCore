using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Voice.Models;

namespace CrestApps.OrchardCore.ContactCenter.Services;

/// <summary>
/// A live call an AI voice agent is holding.
/// </summary>
/// <param name="Activity">The call's automated activity.</param>
/// <param name="Call">The live call.</param>
internal sealed record LiveAIVoiceCall(OmnichannelActivity Activity, AILiveCall Call);

/// <summary>
/// Reads the calls an AI voice agent is holding right now: automated phone activities in progress that were not
/// escalated to a person and carry a live call. The live dashboard and the supervision AI tools both read them here.
/// </summary>
internal static class LiveAIVoiceCalls
{
    /// <summary>
    /// Reads the live call of each activity, leaving out activities that carry none.
    /// </summary>
    /// <param name="activities">The activities.</param>
    /// <returns>The live calls, in the order of the activities.</returns>
    public static IReadOnlyList<LiveAIVoiceCall> Read(IEnumerable<OmnichannelActivity> activities)
    {
        ArgumentNullException.ThrowIfNull(activities);

        var calls = new List<LiveAIVoiceCall>();

        foreach (var activity in activities)
        {
            if (activity.TryGet<AILiveCall>(out var liveCall))
            {
                calls.Add(new LiveAIVoiceCall(activity, liveCall));
            }
        }

        return calls;
    }
}
