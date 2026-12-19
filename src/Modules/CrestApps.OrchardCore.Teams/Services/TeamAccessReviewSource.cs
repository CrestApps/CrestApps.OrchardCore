using CrestApps.OrchardCore.Users;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Teams.Services;

/// <summary>
/// Gives the access review the teams each user is in today and their role in each. A team widens what its members see
/// wherever a record family scopes by team, such as a desk's team view of tickets.
/// </summary>
internal sealed class TeamAccessReviewSource : IAccessReviewSource
{
    public const string ScopeKind = "Team";

    private readonly ITeamManager _teams;
    private readonly ITeamMembershipService _memberships;
    private readonly ILocalClock _localClock;

    public TeamAccessReviewSource(ITeamManager teams, ITeamMembershipService memberships, ILocalClock localClock)
    {
        _teams = teams;
        _memberships = memberships;
        _localClock = localClock;
    }

    public string Name => "Teams";

    public async Task<IReadOnlyList<AccessReviewMembership>> ListAsync(IReadOnlyCollection<string> userIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userIds);

        // Teams are configuration: a site has tens or hundreds of them.
        var names = (await _teams.GetAllAsync(cancellationToken)).ToDictionary(team => team.ItemId, team => team.Name, StringComparer.Ordinal);
        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);
        var memberships = new List<AccessReviewMembership>();

        foreach (var userId in userIds)
        {
            foreach (var member in await _memberships.GetMembershipsAsync(userId, today, cancellationToken))
            {
                memberships.Add(new AccessReviewMembership
                {
                    UserId = userId,
                    ScopeKind = ScopeKind,
                    ScopeId = member.TeamId,
                    ScopeName = names.TryGetValue(member.TeamId ?? string.Empty, out var name) ? name : member.TeamId,
                    Role = member.Role,
                });
            }
        }

        return memberships;
    }
}
