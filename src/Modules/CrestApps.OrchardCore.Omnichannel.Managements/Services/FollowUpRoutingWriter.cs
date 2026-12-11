using CrestApps.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Models;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// Writes where a TryAgain or NewActivity action sends its follow-up, as the action's Follow-Up Routing card saves it:
/// to the same place as before, to an agent, or to a dialer profile (which offers it to whichever agent is free, so it
/// keeps no owner of its own), on a campaign, and the pool of users an owner is picked from. The card and the
/// <c>saveSubjectAction</c> AI tool write it here; the rules (a dialer profile that exists, a user or a pool to pick
/// from) stay on the action's handler, which every save runs.
/// </summary>
internal static class FollowUpRoutingWriter
{
    /// <summary>
    /// Writes the routing and the owner pool, and returns the owner assignment the action keeps.
    /// </summary>
    /// <param name="action">The TryAgain or NewActivity action.</param>
    /// <param name="target">Where the follow-up goes.</param>
    /// <param name="campaignId">The campaign it goes on, or <see langword="null"/> to keep the activity's.</param>
    /// <param name="dialerProfileId">The dialer profile, for <see cref="FollowUpRoutingTarget.Dialer"/>.</param>
    /// <param name="assignTo">The owner assignment asked for.</param>
    /// <param name="pool">The pool an owner is picked from, for <see cref="SubjectActionOwnerAssignmentType.Pool"/>.</param>
    /// <returns>The owner assignment to keep: a dialer profile keeps no owner of its own.</returns>
    public static SubjectActionOwnerAssignmentType Write(
        SubjectAction action,
        FollowUpRoutingTarget target,
        string campaignId,
        string dialerProfileId,
        SubjectActionOwnerAssignmentType assignTo,
        FollowUpOwnerPoolMetadata pool)
    {
        ArgumentNullException.ThrowIfNull(action);

        var dialedByProfile = target == FollowUpRoutingTarget.Dialer;

        // A dialer profile offers the follow-up to whichever agent is free, so it keeps no owner of its own.
        var assignment = dialedByProfile ? SubjectActionOwnerAssignmentType.SameOwner : assignTo;

        action.Put(new FollowUpRoutingMetadata
        {
            Target = target,
            CampaignId = string.IsNullOrWhiteSpace(campaignId) ? null : campaignId.Trim(),
            DialerProfileId = dialedByProfile ? dialerProfileId?.Trim() : null,
        });

        pool ??= new FollowUpOwnerPoolMetadata();
        var isPool = assignment == SubjectActionOwnerAssignmentType.Pool;

        action.Put(new FollowUpOwnerPoolMetadata
        {
            Source = pool.Source,
            TeamId = isPool && pool.Source == FollowUpOwnerPoolSource.Team ? pool.TeamId?.Trim() : null,
            RoleNames = isPool && pool.Source == FollowUpOwnerPoolSource.Roles ? Clean(pool.RoleNames) : [],
            UserIds = isPool && pool.Source == FollowUpOwnerPoolSource.Users ? Clean(pool.UserIds) : [],
            Strategy = pool.Strategy,
        });

        return assignment;
    }

    private static string[] Clean(IEnumerable<string> values)
        => (values ?? []).Where(value => !string.IsNullOrWhiteSpace(value)).Select(value => value.Trim()).Distinct(StringComparer.Ordinal).ToArray();
}
