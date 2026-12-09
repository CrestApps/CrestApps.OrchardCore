using CrestApps.Core.Models;
using CrestApps.OrchardCore.Omnichannel.Core;
using CrestApps.OrchardCore.Omnichannel.Core.Indexes;
using CrestApps.OrchardCore.Omnichannel.Core.Models;
using OrchardCore.Lists.Indexes;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Omnichannel.Managements.Services;

/// <summary>
/// An account's contacts and their activities, as the account's Activities page lists them: an account holds its
/// contacts through its list part. The page and the AI tools read them here.
/// </summary>
internal static class CrmAccountActivities
{
    /// <summary>
    /// Gets the content item ids of the records the account holds.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="accountContentItemId">The account's content item id.</param>
    /// <returns>The ids of the account's contacts and other records.</returns>
    public static async Task<string[]> GetMemberIdsAsync(ISession session, string accountContentItemId)
        => (await session.QueryIndex<ContainedPartIndex>(index => index.ListContentItemId == accountContentItemId)
            .ListAsync())
            .Select(index => index.ContentItemId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    /// <summary>
    /// Pages the scheduled manual activities (soonest first) or the completed activities (latest first) of the given
    /// contacts.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="contactIds">The contacts' content item ids.</param>
    /// <param name="completed">Whether to page the completed activities.</param>
    /// <param name="page">The page, from 1.</param>
    /// <param name="pageSize">The page size.</param>
    /// <returns>The page and the total.</returns>
    public static async Task<PageResult<OmnichannelActivity>> PageAsync(ISession session, string[] contactIds, bool completed, int page, int pageSize)
    {
        if (contactIds is null || contactIds.Length == 0)
        {
            return new PageResult<OmnichannelActivity> { Count = 0, Entries = [] };
        }

        var query = completed
            ? session.Query<OmnichannelActivity, OmnichannelActivityIndex>(index =>
                index.ContactContentItemId.IsIn(contactIds) &&
                index.Status == ActivityStatus.Completed,
                collection: OmnichannelConstants.CollectionName)
                .OrderByDescending(index => index.CompletedUtc)
                .ThenBy(index => index.Id)
            : session.Query<OmnichannelActivity, OmnichannelActivityIndex>(index =>
                index.ContactContentItemId.IsIn(contactIds) &&
                index.Status == ActivityStatus.NotStated &&
                index.InteractionType == ActivityInteractionType.Manual,
                collection: OmnichannelConstants.CollectionName)
                .OrderBy(index => index.ScheduledUtc)
                .ThenBy(index => index.Id);

        var skip = (Math.Max(page, 1) - 1) * pageSize;

        return new PageResult<OmnichannelActivity>
        {
            Count = await query.CountAsync(),
            Entries = (await query.Skip(skip).Take(pageSize).ListAsync()).ToArray(),
        };
    }
}
