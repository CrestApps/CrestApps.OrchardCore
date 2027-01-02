using System.Runtime.CompilerServices;
using CrestApps.OrchardCore.Users.Core;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.AuditTrail.Indexes;
using OrchardCore.AuditTrail.Models;
using OrchardCore.DataSources;
using OrchardCore.Users.Indexes;
using OrchardCore.Users.Models;
using YesSql;
using ISession = YesSql.ISession;

namespace CrestApps.OrchardCore.Users.AccessReview;

/// <summary>
/// When users last signed in, for the access review.
/// </summary>
public interface IAccessReviewSignIns
{
    /// <summary>
    /// Gets when each of some users last signed in, in UTC; a user who never did (or whose sign-in is no longer kept) is
    /// left out.
    /// </summary>
    /// <param name="userIds">The users.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    Task<IReadOnlyDictionary<string, DateTime>> GetLastSignInsAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default);
}

/// <summary>
/// No sign-ins are recorded: the Audit Trail is off.
/// </summary>
internal sealed class NoAccessReviewSignIns : IAccessReviewSignIns
{
    private static readonly IReadOnlyDictionary<string, DateTime> _none = new Dictionary<string, DateTime>(StringComparer.Ordinal);

    public Task<IReadOnlyDictionary<string, DateTime>> GetLastSignInsAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
        => Task.FromResult(_none);
}

/// <summary>
/// Reads the last sign-in of each user from the Audit Trail, where Orchard Core's Users Audit Trail records each one
/// (category <c>User</c>, event <c>LoggedIn</c>, correlated by the user's id). It keeps them for the Audit Trail's
/// retention, so a sign-in older than that is not known.
/// </summary>
internal sealed class AuditTrailAccessReviewSignIns : IAccessReviewSignIns
{
    internal const string UserCategory = "User";
    internal const string LoggedInEvent = "LoggedIn";

    private readonly ISession _session;

    public AuditTrailAccessReviewSignIns(ISession session)
    {
        _session = session;
    }

    public async Task<IReadOnlyDictionary<string, DateTime>> GetLastSignInsAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
    {
        var signIns = new Dictionary<string, DateTime>(StringComparer.Ordinal);

        // One indexed lookup of the newest sign-in per user: a page holds at most a hundred users.
        foreach (var userId in userIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var latest = await _session.QueryIndex<AuditTrailEventIndex>(
                    index => index.Category == UserCategory && index.Name == LoggedInEvent && index.CorrelationId == userId,
                    AuditTrailEvent.Collection)
                .OrderByDescending(index => index.CreatedUtc)
                .FirstOrDefaultAsync(cancellationToken);

            if (latest is not null)
            {
                signIns[userId] = latest.CreatedUtc;
            }
        }

        return signIns;
    }
}

/// <summary>
/// The pieces the access review data sets share: the permission check and reading users a page at a time.
/// </summary>
internal static class AccessReviewSupport
{
    /// <summary>
    /// The users read at once.
    /// </summary>
    public const int PageSize = 100;

    /// <summary>
    /// The data source and data set that describe a user, which the review's user ids point at.
    /// </summary>
    public static readonly DataFieldReference UserReference = new("Users", "Users", "UserId");

    public static async Task<bool> CanReadAsync(IAuthorizationService authorizationService, DataSourceContext context)
        => context?.User is not null && await authorizationService.AuthorizeAsync(context.User, UserPermissions.ViewAccessReview);

    /// <summary>
    /// Reads every user in pages, in the order they were made, and detaches each page once read.
    /// </summary>
    public static async IAsyncEnumerable<IReadOnlyList<User>> ReadUserPagesAsync(ISession session, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        long after = 0;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var last = after;
            var users = (await session.Query<User, UserIndex>(index => index.DocumentId > last)
                .OrderBy(index => index.DocumentId)
                .Take(PageSize)
                .ListAsync(cancellationToken)).ToList();

            if (users.Count == 0)
            {
                yield break;
            }

            after = users[^1].Id;

            yield return users;

            session.Detach(users);

            if (users.Count < PageSize)
            {
                yield break;
            }
        }
    }
}
