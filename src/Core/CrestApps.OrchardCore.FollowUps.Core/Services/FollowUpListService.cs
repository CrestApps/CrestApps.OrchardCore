using System.Security.Claims;
using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.FollowUps.Models;
using CrestApps.OrchardCore.Records;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Reads pages of the follow-ups list, with only the follow-ups of records the reader may see.
/// </summary>
/// <remarks>
/// Who may see a record is asked of the module that keeps it, a batch of records at a time, so it can't be a condition of
/// the query. Every match is looked at, in the index only, or the count and the pages would tell of hidden ones.
/// </remarks>
public sealed class FollowUpListService
{
    /// <summary>
    /// How many follow-ups are looked at at a time.
    /// </summary>
    public const int BatchSize = 500;

    private readonly ISession _session;
    private readonly FollowUpAccess _access;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpListService"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    /// <param name="access">Who may see which follow-ups.</param>
    public FollowUpListService(ISession session, FollowUpAccess access)
    {
        _session = session;
        _access = access;
    }

    /// <summary>
    /// Lists a page of follow-ups: open ones by when their next step is due, others newest first.
    /// </summary>
    /// <param name="query">The filters.</param>
    /// <param name="user">The reader.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to return.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many the reader may see, and the page.</returns>
    public async Task<(int Count, IReadOnlyList<FollowUp> Items)> ListPageAsync(FollowUpListQuery query, ClaimsPrincipal user, int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var source = _session.QueryIndex<FollowUpIndex>(collection: FollowUpsConstants.CollectionName);

        if (!string.IsNullOrEmpty(query.Kind))
        {
            var kind = query.Kind;
            source = source.Where(index => index.Kind == kind);
        }

        if (!string.IsNullOrEmpty(query.Subject))
        {
            var subject = query.Subject;
            source = source.Where(index => index.Subject == subject);
        }

        var byDue = false;

        if (string.Equals(query.State, FollowUpListQuery.OpenState, StringComparison.OrdinalIgnoreCase))
        {
            string[] open = [nameof(FollowUpState.Active), nameof(FollowUpState.Paused)];
            source = source.Where(index => index.State.IsIn(open));
            byDue = true;
        }
        else if (Enum.TryParse<FollowUpState>(query.State, ignoreCase: true, out var state))
        {
            var name = state.ToString();
            source = source.Where(index => index.State == name);
            byDue = state is FollowUpState.Active or FollowUpState.Paused;
        }

        if (query.DueBeforeUtc is { } dueBeforeUtc)
        {
            // The steps of a paused follow-up keep their times, but none is due while it is on hold.
            var active = nameof(FollowUpState.Active);
            source = source.Where(index => index.State == active && index.NextDueUtc != null && index.NextDueUtc <= dueBeforeUtc);
            byDue = true;
        }

        source = byDue
            ? source.OrderBy(index => index.NextDueUtc).ThenBy(index => index.Id)
            : source.OrderByDescending(index => index.CreatedUtc).ThenByDescending(index => index.Id);

        var known = new Dictionary<RecordRef, bool>();
        var visible = new List<string>();

        for (var start = 0; ; start += BatchSize)
        {
            var batch = (await source.Skip(start).Take(BatchSize).ListAsync(cancellationToken))
                .Select(index => (index.ItemId, Subject: SubjectOf(index)))
                .ToList();
            var unknown = batch.Select(row => row.Subject).Where(subject => !known.ContainsKey(subject)).Distinct().ToList();

            if (unknown.Count > 0)
            {
                var seen = await _access.GetVisibleAsync(user, unknown, cancellationToken);

                foreach (var subject in unknown)
                {
                    known[subject] = seen.Contains(subject);
                }
            }

            visible.AddRange(batch.Where(row => known[row.Subject]).Select(row => row.ItemId));

            if (batch.Count < BatchSize)
            {
                break;
            }
        }

        var page = visible.Skip(skip).Take(take).ToArray();

        if (page.Length == 0)
        {
            return (visible.Count, []);
        }

        var items = (await _session.Query<FollowUp, FollowUpIndex>(index => index.ItemId.IsIn(page), collection: FollowUpsConstants.CollectionName).ListAsync(cancellationToken))
            .ToDictionary(followUp => followUp.ItemId, StringComparer.Ordinal);

        return (visible.Count, [.. page.Where(items.ContainsKey).Select(itemId => items[itemId])]);
    }

    private static RecordRef SubjectOf(FollowUpIndex index)
        => new(index.SubjectKind, index.Subject?.Length > index.SubjectKind?.Length ? index.Subject[(index.SubjectKind.Length + 1)..] : null);
}
