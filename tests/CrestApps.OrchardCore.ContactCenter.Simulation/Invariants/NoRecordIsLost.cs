using CrestApps.OrchardCore.Omnichannel.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Models;
using CrestApps.OrchardCore.ContactCenter.Core.Services;
using CrestApps.OrchardCore.ContactCenter.Models;

namespace CrestApps.OrchardCore.ContactCenter.Simulation;

/// <summary>
/// No record of a campaign is lost: each is finished, waits in the queue, or has a next time.
/// </summary>
public sealed class NoRecordIsLost : ICallInvariant
{
    /// <inheritdoc/>
    public string Id => "I12";

    /// <inheritdoc/>
    public IEnumerable<string> Check(WorldView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        if (!view.HasEnded)
        {
            yield break;
        }

        foreach (var activity in GetLost(view.Activities, view.QueueItems, view.NowUtc))
        {
            yield return $"The record for {activity.PreferredDestination} is {activity.Status}, in no queue and without a next time.";
        }
    }

    /// <summary>
    /// Gets the records nobody will look at again.
    /// </summary>
    /// <param name="activities">The records.</param>
    /// <param name="queueItems">What waits or is with an agent.</param>
    /// <param name="utcNow">The moment it is.</param>
    /// <returns>The records.</returns>
    internal static IEnumerable<OmnichannelActivity> GetLost(IEnumerable<OmnichannelActivity> activities, IReadOnlyList<QueueItem> queueItems, DateTime utcNow)
        => activities.Where(activity =>
            activity.Status is not (ActivityStatus.Completed or ActivityStatus.Cancelled or ActivityStatus.Failed or ActivityStatus.Purged) &&
            !(activity.ScheduledUtc > utcNow) &&
            !queueItems.Any(item => item.ActivityItemId == activity.ItemId));
}
