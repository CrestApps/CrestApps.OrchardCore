using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Approvals.Models;
using CrestApps.OrchardCore.Teams.Services;
using OrchardCore.Localization;
using OrchardCore.Modules;

namespace CrestApps.OrchardCore.Approvals.Services;

/// <summary>
/// The members of a team (the rule's value is the team's id), with its sub-teams, as they are on the day the question is
/// asked, so a person who joins or leaves the team is an approver from that day. With a minimum on the rule
/// (<see cref="ApproverRule.MinimumApprovals"/>), that many members must approve the stage. Registered with Teams on.
/// </summary>
internal sealed class TeamApproverRuleProvider : IApproverRuleProvider
{
    private readonly ITeamMembershipService _teams;
    private readonly ILocalClock _localClock;

    public TeamApproverRuleProvider(ITeamMembershipService teams, ILocalClock localClock)
    {
        _teams = teams;
        _localClock = localClock;
    }

    public string Name
        => ApproverRuleKinds.Team;

    [JsonIgnore]
    public LocalizationSource DisplayName { get; } = LocalizationSource.Create<TeamApproverRuleProvider>("Members of the team");

    public bool NeedsValue
        => true;

    public bool DependsOnRequest
        => false;

    public async Task<bool> IsNamedAsync(ApproverRule rule, ApprovalRequest request, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => !string.IsNullOrWhiteSpace(rule?.Value)
            && user?.FindFirstValue(ClaimTypes.NameIdentifier) is { Length: > 0 } userId
            && (await GetUserIdsAsync(rule, request, cancellationToken)).Contains(userId, StringComparer.Ordinal);

    public async Task<IReadOnlyList<string>> GetUserIdsAsync(ApproverRule rule, ApprovalRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rule?.Value))
        {
            return [];
        }

        var today = DateOnly.FromDateTime((await _localClock.GetLocalNowAsync()).DateTime);

        return [.. (await _teams.GetMembersAsync(rule.Value.Trim(), includeSubTeams: true, on: today, cancellationToken))
            .Select(member => member.UserId)
            .Where(id => !string.IsNullOrEmpty(id))
            .Distinct(StringComparer.Ordinal)];
    }
}
