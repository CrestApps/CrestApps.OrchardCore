using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Workforce.AI.Access;

/// <summary>
/// Checks who may work with the time off of the teams they manage, as the time-off pages do: deciding requests and
/// asking for a worker needs the permission to approve time off, changing a balance the one to adjust balances, and reading a worker's balances either one.
/// </summary>
internal sealed class TeamTimeOffPolicy : ManagedTeamsPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TeamTimeOffPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scopeService">The service that knows which teams a user manages.</param>
    public TeamTimeOffPolicy(
        IAuthorizationService authorizationService,
        IWorkforceScopeService scopeService)
        : base(authorizationService, scopeService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => WorkforcePermissions.ApproveTimeOff;

    /// <summary>
    /// Determines whether a user may pick the tools. Either time-off permission is enough; the call asks for the one it needs.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick them.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, WorkforcePermissions.ApproveTimeOff) ||
            await AuthorizationService.AuthorizeAsync(user, WorkforcePermissions.AdjustTimeOffBalances);
    }

    /// <inheritdoc/>
    protected override Task<bool> HasPermissionAsync(AIToolAccessContext context)
    {
        return context.ToolName switch
        {
            GetWorkerTimeOffTool.ToolName => CanOfferAsync(context.User),
            AdjustTimeOffBalanceTool.ToolName => AuthorizationService.AuthorizeAsync(context.User, WorkforcePermissions.AdjustTimeOffBalances),
            _ => base.HasPermissionAsync(context),
        };
    }

    /// <inheritdoc/>
    protected override async ValueTask<bool> IsInScopeAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        return context.ToolName switch
        {
            ListTimeOffRequestsTool.ToolName => await NamesOwnTeamAndWorkerAsync(context, scope, cancellationToken),
            DecideTimeOffRequestTool.ToolName => await NamesOwnRecordsAsync(context, "requestIds", scope,
                async id => (await context.Services.GetRequiredService<ITimeOffRequestService>().FindAsync(id, cancellationToken))?.TeamId),
            GetWorkerTimeOffTool.ToolName or AdjustTimeOffBalanceTool.ToolName or RequestTimeOffForWorkerTool.ToolName => await NamesOwnWorkerAsync(context, context.Arguments, cancellationToken),
            _ => false,
        };
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.ToolName switch
        {
            ListTimeOffRequestsTool.ToolName => "The current user sees the time-off requests of the teams they manage. Leave teamName out for all of those teams, or name one of them, and name only workers of those teams (workerId, or a workerName only one person has).",
            DecideTimeOffRequestTool.ToolName => "Nothing was decided: the current user does not manage the team of every time-off request with these IDs. Use listTimeOffRequests with a team they manage to find the right ones.",
            _ => "The current user manages no such worker. Name one worker of a team they manage by workerId, or by a workerName only one person has.",
        };
    }

    /// <inheritdoc/>
    protected override async ValueTask<string> GetRecordRefusalAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return context.ToolName switch
        {
            AdjustTimeOffBalanceTool.ToolName => await GetOwnWorkerRefusalAsync(context, cancellationToken),

            // Canceling gives the days back, which is no decision on the request.
            DecideTimeOffRequestTool.ToolName when !string.Equals(WorkforceAdminTools.Read(context.Arguments, "decision"), "Cancel", StringComparison.OrdinalIgnoreCase) => await GetOwnRecordsRefusalAsync(context, "requestIds",
                async id => (await context.Services.GetRequiredService<ITimeOffRequestService>().FindAsync(id, cancellationToken))?.WorkerId, cancellationToken),
            _ => null,
        };
    }
}
