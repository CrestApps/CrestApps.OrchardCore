using CrestApps.OrchardCore.Accounts.Indexes;
using CrestApps.OrchardCore.Staff.Services;
using YesSql;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// The accounts a member of staff looks after, from the account team index: the published accounts whose team names
/// the user's staff record as the owner or as one of the team.
/// </summary>
internal sealed class AccountScopeService : IAccountScopeService
{
    private readonly ISession _session;
    private readonly IStaffDirectory _staff;

    public AccountScopeService(ISession session, IStaffDirectory staff)
    {
        _session = session;
        _staff = staff;
    }

    public async Task<IReadOnlyCollection<string>> GetAccountIdsAsync(string userId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(userId) || await _staff.FindByUserIdAsync(userId, cancellationToken) is not { } member || string.IsNullOrEmpty(member.ItemId))
        {
            return [];
        }

        var staffMemberId = member.ItemId;
        var rows = await _session.QueryIndex<AccountTeamIndex>(index => index.StaffMemberId == staffMemberId && index.Published)
            .ListAsync(cancellationToken);

        return [.. rows.Select(row => row.AccountContentItemId).Where(id => !string.IsNullOrEmpty(id)).Distinct(StringComparer.Ordinal)];
    }
}
