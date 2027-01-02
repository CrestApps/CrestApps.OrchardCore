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

        foreach (var activity in view.Activities)
        {
            if (activity.Status is ActivityStatus.Completed or ActivityStatus.Cancelled or ActivityStatus.Failed or ActivityStatus.Purged ||
                activity.ScheduledUtc > view.NowUtc ||
                view.QueueItems.Any(item => item.ActivityItemId == activity.ItemId))
            {
                continue;
            }

            yield return $"The record for {activity.PreferredDestination} is {activity.Status}, in no queue and without a next time.";
        }
    }
}
