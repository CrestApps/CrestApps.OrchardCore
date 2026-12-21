using CrestApps.OrchardCore.FollowUps.Core.Indexes;
using CrestApps.OrchardCore.FollowUps.Models;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.FollowUps.Core.Services;

/// <summary>
/// Reads pages of the follow-ups list.
/// </summary>
public sealed class FollowUpListService
{
    private readonly ISession _session;

    /// <summary>
    /// Initializes a new instance of the <see cref="FollowUpListService"/> class.
    /// </summary>
    /// <param name="session">The session.</param>
    public FollowUpListService(ISession session)
    {
        _session = session;
    }

    /// <summary>
    /// Lists a page of follow-ups: open ones by when their next step is due, others newest first.
    /// </summary>
    /// <param name="query">The filters.</param>
    /// <param name="skip">How many to skip.</param>
    /// <param name="take">How many to return.</param>
    /// <param name="cancellationToken">The token to monitor for cancellation requests.</param>
    /// <returns>How many match, and the page.</returns>
    public async Task<(int Count, IReadOnlyList<FollowUp> Items)> ListPageAsync(FollowUpListQuery query, int skip, int take, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var source = _session.Query<FollowUp, FollowUpIndex>(collection: FollowUpsConstants.CollectionName);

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
            source = source.Where(index => index.NextDueUtc != null && index.NextDueUtc <= dueBeforeUtc);
            byDue = true;
        }

        var count = await source.CountAsync(cancellationToken);

        var ordered = byDue
            ? source.OrderBy(index => index.NextDueUtc).ThenBy(index => index.Id)
            : source.OrderByDescending(index => index.CreatedUtc).ThenByDescending(index => index.Id);

        var items = await ordered.Skip(skip).Take(take).ListAsync(cancellationToken);

        return (count, [.. items]);
    }
}
