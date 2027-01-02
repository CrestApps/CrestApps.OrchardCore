using CrestApps.OrchardCore.TimeTracker.Core.Indexes;
using CrestApps.OrchardCore.TimeTracker.Models;
using YesSql;
using YesSql.Services;
using IClock = OrchardCore.Modules.IClock;

namespace CrestApps.OrchardCore.TimeTracker.Core.Services;

/// <summary>
/// Turns a <see cref="TimeEntryQuery"/> into the filters of a database query.
/// </summary>
internal static class TimeEntrySearch
{
    /// <summary>
    /// Adds the filters of a query.
    /// </summary>
    /// <param name="search">The database query.</param>
    /// <param name="query">What to find.</param>
    /// <returns>The database query.</returns>
    public static IQuery<TimeEntry, TimeEntryIndex> Apply(IQuery<TimeEntry, TimeEntryIndex> search, TimeEntryQuery query)
    {
        if (query.UserIds is { } userIds)
        {
            var ids = userIds.ToArray();

            search = search.Where(index => index.UserId.IsIn(ids));
        }

        if (!string.IsNullOrEmpty(query.StageId))
        {
            search = search.Where(index => index.StageId == query.StageId);
        }

        if (!string.IsNullOrEmpty(query.SourceRef))
        {
            search = search.Where(index => index.SourceRef == query.SourceRef);
        }

        if (!string.IsNullOrEmpty(query.Source))
        {
            search = search.Where(index => index.Source == query.Source);
        }

        if (query.SourceRefs is { } sourceRefs)
        {
            var refs = sourceRefs.ToArray();

            search = search.Where(index => index.SourceRef.IsIn(refs));
        }

        if (query.ChargedTo is { } chargedTo)
        {
            var charged = chargedTo.ToString();

            search = search.Where(index => index.ChargedTo == charged);
        }

        if (!string.IsNullOrEmpty(query.WorkRoleId))
        {
            var workRoleId = query.WorkRoleId;

            search = search.Where(index => index.WorkRoleId == workRoleId);
        }

        if (query.ApprovalState is { } approvalState)
        {
            var state = approvalState.ToString();

            // Entries indexed before approvals existed have no state: they are open.
            search = approvalState == TimeEntryApprovalState.Open
                ? search.Where(index => index.ApprovalState == state || index.ApprovalState == null)
                : search.Where(index => index.ApprovalState == state);
        }

        if (query.FromUtc is { } from)
        {
            search = search.Where(index => index.EndUtc > from);
        }

        if (query.ToUtc is { } to)
        {
            search = search.Where(index => index.StartUtc < to);
        }

        return search;
    }
}
