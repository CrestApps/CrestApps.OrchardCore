using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.Staff.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Accounts.Services;

/// <summary>
/// Resolves an account's manager (the owner of its account team) and its team to the users of those staff members.
/// </summary>
internal sealed class AccountTeamResolver : IAccountTeamResolver
{
    private readonly IContentManager _contentManager;
    private readonly IStaffDirectory _staff;

    public AccountTeamResolver(IContentManager contentManager, IStaffDirectory staff)
    {
        _contentManager = contentManager;
        _staff = staff;
    }

    public async Task<IReadOnlyList<string>> GetUserIdsAsync(string accountId, AccountTeamRole role, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(accountId)
            || await _contentManager.GetAsync(accountId, VersionOptions.Latest) is not { } account
            || !account.TryGet<AccountTeamPart>(out var team))
        {
            return [];
        }

        return await ResolveAsync(team, role, cancellationToken);
    }

    internal async Task<IReadOnlyList<string>> ResolveAsync(AccountTeamPart team, AccountTeamRole role, CancellationToken cancellationToken)
    {
        var staffIds = new List<string>();

        if (!string.IsNullOrEmpty(team.OwnerStaffId))
        {
            staffIds.Add(team.OwnerStaffId);
        }

        if (role == AccountTeamRole.Team)
        {
            staffIds.AddRange(team.TeamStaffIds ?? []);
        }

        if (staffIds.Count == 0)
        {
            return [];
        }

        var members = await _staff.GetAsync(staffIds.Distinct(StringComparer.Ordinal), cancellationToken);

        return [.. staffIds
            .Distinct(StringComparer.Ordinal)
            .Select(id => members.TryGetValue(id, out var member) ? member.UserId : null)
            .Where(userId => !string.IsNullOrEmpty(userId))
            .Distinct(StringComparer.Ordinal)];
    }
}
