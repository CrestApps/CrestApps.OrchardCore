using System.Globalization;
using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Staff.Services;
using CrestApps.OrchardCore.Teams.Services;
using CrestApps.OrchardCore.Workforce.AI;
using CrestApps.OrchardCore.Workforce.Core;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Workforce.AI.Access;

/// <summary>
/// Checks who may see who is working, find cover for a shift and check a schedule against the labor rules: the managers and
/// schedulers of the team. That role is enough, so no permission is asked for.
/// </summary>
internal sealed class TeamOverviewPolicy : ManagedTeamsPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TeamOverviewPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scopeService">The service that knows which teams a user manages.</param>
    public TeamOverviewPolicy(
        IAuthorizationService authorizationService,
        IWorkforceScopeService scopeService)
        : base(authorizationService, scopeService)
    {
    }

    /// <summary>
    /// Gets the permission that covers every team. A manager or scheduler of a team needs none for that team.
    /// </summary>
    public override Permission Permission => WorkforcePermissions.ManageAllWorkforce;

    /// <summary>
    /// Determines whether a user may pick the tools: whoever manages at least one team.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick them.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        var scope = await ScopeService.GetManagedScopeAsync(user);

        return scope.All || scope.TeamIds.Count > 0;
    }

    /// <inheritdoc/>
    protected override Task<bool> HasPermissionAsync(AIToolAccessContext context)
    {
        return Task.FromResult(true);
    }

    /// <inheritdoc/>
    protected override async ValueTask<bool> IsInScopeAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        return context.ToolName switch
        {
            WhoIsWorkingTool.ToolName or ExplainViolationsTool.ToolName => await NamesOwnTeamByNameAsync(context, scope, cancellationToken),
            FindCoverTool.ToolName => await NamesOwnAbsentWorkerAsync(context, scope, cancellationToken),
            _ => false,
        };
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.ToolName == FindCoverTool.ToolName
            ? "Nobody with that name works on that day in a team the current user manages. Give the worker's full name (workerName) and the day as yyyy-MM-dd (date)."
            : "The current user sees the teams they manage. Name one of them (teamName).";
    }

    // These tools find a team by its name only. When teams share a name, every one of them must be the caller's.
    private static async Task<bool> NamesOwnTeamByNameAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        if (WorkforceNames.Normalize(WorkforceAdminTools.Read(context.Arguments, "teamName")) is not { } teamName)
        {
            return false;
        }

        var teams = (await context.Services.GetRequiredService<ITeamManager>().GetAllAsync(cancellationToken))
            .Where(team => WorkforceNames.Normalize(team.Name) == teamName)
            .ToList();

        return teams.Count > 0 && teams.All(team => scope.Covers(team.ItemId));
    }

    // Finds the person as the tool does: the first team, in the order of the teams, where somebody has that name on that day.
    private static async Task<bool> NamesOwnAbsentWorkerAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        var workerName = WorkforceNames.Normalize(WorkforceAdminTools.Read(context.Arguments, "workerName"));
        var day = WorkforceAdminTools.Read(context.Arguments, "date");

        if (workerName is null || !DateOnly.TryParse(day?.Length > 10 ? day[..10] : day, CultureInfo.InvariantCulture, out var date))
        {
            return false;
        }

        var workers = context.Services.GetRequiredService<IStaffMemberManager>();

        foreach (var team in await context.Services.GetRequiredService<ITeamManager>().GetAllAsync(cancellationToken))
        {
            if ((await workers.ListByTeamAsync(team.ItemId, date, cancellationToken)).FirstOrDefault(worker => WorkforceNames.Normalize(worker.DisplayName) == workerName) is { } absent)
            {
                // The tool offers the members of the team of the worker's shift, which can be another team.
                var (_, shift) = await FindCoverTool.FindShiftAsync(context.Services, absent, date, cancellationToken);

                return scope.Covers(team.ItemId) && (shift is null || scope.Covers(shift.TeamId));
            }
        }

        return false;
    }
}
