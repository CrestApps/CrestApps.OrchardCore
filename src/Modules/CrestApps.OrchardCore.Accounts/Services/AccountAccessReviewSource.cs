using CrestApps.OrchardCore.Accounts.Indexes;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Users;
using OrchardCore.ContentManagement;
using YesSql;
using YesSql.Services;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// Gives the access review the customer accounts each user is a member of and whether they administer it. A member sees
/// the account's records in the portal (an administrator sees all of them and manages the members).
/// </summary>
internal sealed class AccountAccessReviewSource : IAccessReviewSource
{
    public const string ScopeKind = "Account";

    private readonly ISession _session;

    public AccountAccessReviewSource(ISession session)
    {
        _session = session;
    }

    public string Name => "Accounts";

    public async Task<IReadOnlyList<AccessReviewMembership>> ListAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userIds);

        var ids = userIds.Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal).ToArray();

        if (ids.Length == 0)
        {
            return [];
        }

        var wanted = new HashSet<string>(ids, StringComparer.Ordinal);

        // The published accounts the page's users are members of; a page holds at most a hundred users.
        var accounts = await _session
            .Query<ContentItem, AccountMemberIndex>(index => index.UserId.IsIn(ids) && index.Published)
            .ListAsync(cancellationToken);
        var memberships = new List<AccessReviewMembership>();

        foreach (var account in accounts.DistinctBy(item => item.ContentItemId, StringComparer.Ordinal))
        {
            if (!account.TryGet<AccountMembersPart>(out var part))
            {
                continue;
            }

            foreach (var member in part.Members.Where(item => item.UserId is not null && wanted.Contains(item.UserId)))
            {
                memberships.Add(new AccessReviewMembership
                {
                    UserId = member.UserId,
                    ScopeKind = ScopeKind,
                    ScopeId = account.ContentItemId,
                    ScopeName = account.DisplayText,
                    Role = member.Role.ToString(),
                });
            }
        }

        return memberships;
    }
}
