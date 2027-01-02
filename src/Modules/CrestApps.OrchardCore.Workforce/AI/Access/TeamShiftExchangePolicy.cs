using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.Workforce.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Workforce.AI.Access;

/// <summary>
/// Checks who may manage the open shifts and the shift trades of the teams they manage, as the Open Shifts and Shift Trades
/// pages do. Each of the two has its own permission.
/// </summary>
internal sealed class TeamShiftExchangePolicy : ManagedTeamsPolicy
{
    /// <summary>
    /// Initializes a new instance of the <see cref="TeamShiftExchangePolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="scopeService">The service that knows which teams a user manages.</param>
    public TeamShiftExchangePolicy(
        IAuthorizationService authorizationService,
        IWorkforceScopeService scopeService)
        : base(authorizationService, scopeService)
    {
    }

    /// <inheritdoc/>
    public override Permission Permission => WorkforcePermissions.ManageOpenShifts;

    /// <summary>
    /// Determines whether a user may pick the tools. The permission for open shifts or for shift trades is enough; the call
    /// asks for the one it needs.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick them.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return await AuthorizationService.AuthorizeAsync(user, WorkforcePermissions.ManageOpenShifts) ||
            await AuthorizationService.AuthorizeAsync(user, WorkforcePermissions.ApproveShiftTrades);
    }

    /// <inheritdoc/>
    protected override Task<bool> HasPermissionAsync(AIToolAccessContext context)
    {
        return context.ToolName is ListShiftTradesTool.ToolName or CreateShiftTradeTool.ToolName or DecideShiftTradeTool.ToolName
            ? AuthorizationService.AuthorizeAsync(context.User, WorkforcePermissions.ApproveShiftTrades)
            : base.HasPermissionAsync(context);
    }

    /// <inheritdoc/>
    protected override async ValueTask<bool> IsInScopeAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        return context.ToolName switch
        {
            ListOpenShiftsTool.ToolName or PostOpenShiftTool.ToolName => await NamesOwnTeamAsync(context, scope, cancellationToken),
            CancelOpenShiftTool.ToolName => await NamesOwnOpenShiftAsync(context, scope, cancellationToken),
            DecideOpenShiftClaimTool.ToolName => await NamesOwnOpenShiftAsync(context, scope, cancellationToken) &&
                await NamesOwnWorkerAsync(context, context.Arguments, cancellationToken),
            ListShiftTradesTool.ToolName => await NamesOwnTeamAndWorkerAsync(context, scope, cancellationToken),
            CreateShiftTradeTool.ToolName => await NamesOwnWorkersToTradeAsync(context, cancellationToken),
            DecideShiftTradeTool.ToolName => await NamesOwnTradeAsync(context, scope, cancellationToken),
            _ => false,
        };
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return context.ToolName switch
        {
            ListOpenShiftsTool.ToolName or PostOpenShiftTool.ToolName => "The current user works with the open shifts of the teams they manage. Name one of those teams (teamName).",
            CancelOpenShiftTool.ToolName => "Nothing was canceled: the current user manages no team with such an open shift. Use listOpenShifts with a team they manage to find the right one.",
            DecideOpenShiftClaimTool.ToolName => "Nothing was decided: the current user must manage the team of the open shift and the worker. Use listOpenShifts with a team they manage to find both.",
            ListShiftTradesTool.ToolName => "The current user sees the shift trades of the teams they manage. Leave teamName out for all of those teams, or name one of them, and name only workers of those teams (workerId, or a workerName only one person has).",
            CreateShiftTradeTool.ToolName => "Nothing was offered: every worker named must be in a team the current user manages. Name each by ID, or by a name only one person has.",
            _ => "Nothing was decided: the current user must manage the team of the shift trade and the worker who takes the shift. Use listShiftTrades with a team they manage to find the right trade.",
        };
    }

    /// <inheritdoc/>
    protected override async ValueTask<string> GetRecordRefusalAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return context.ToolName switch
        {
            DecideOpenShiftClaimTool.ToolName => await GetOwnWorkerRefusalAsync(context, cancellationToken),
            DecideShiftTradeTool.ToolName => await GetOwnTradeRefusalAsync(context, cancellationToken),
            _ => null,
        };
    }

    // Approving or declining a trade the caller is part of is someone else's call. Canceling, or answering it for the
    // other worker, decides nothing.
    private async Task<string> GetOwnTradeRefusalAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        var decision = WorkforceAdminTools.Read(context.Arguments, "decision");

        if (!string.Equals(decision, "Approve", StringComparison.OrdinalIgnoreCase) && !string.Equals(decision, "Decline", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var (trade, _) = await OpenShiftToolSupport.FindManagedTradeAsync(context.Services, WorkforceAdminTools.Read(context.Arguments, "tradeId"), cancellationToken);

        return trade is null
            ? null
            : await GetOwnRecordRefusalAsync(context, [trade.OfferedByWorkerId, trade.TargetWorkerId, trade.AcceptedByWorkerId], cancellationToken);
    }

    private static async Task<bool> NamesOwnOpenShiftAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        var (shift, _) = await OpenShiftToolSupport.FindManagedShiftAsync(context.Services, WorkforceAdminTools.Read(context.Arguments, "openShiftId"), cancellationToken);

        return scope.Covers(shift?.TeamId);
    }

    private async Task<bool> NamesOwnWorkersToTradeAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (!await NamesOwnWorkerAsync(context, context.Arguments, cancellationToken))
        {
            return false;
        }

        var namesColleague = WorkforceAdminTools.Has(context.Arguments, "targetWorkerId") || WorkforceAdminTools.Has(context.Arguments, "targetWorkerName");

        return !namesColleague || await NamesOwnWorkerAsync(context, OpenShiftToolSupport.TargetArguments(context.Arguments), cancellationToken);
    }

    private async Task<bool> NamesOwnTradeAsync(AIToolAccessContext context, WorkforceScope scope, CancellationToken cancellationToken)
    {
        var (trade, _) = await OpenShiftToolSupport.FindManagedTradeAsync(context.Services, WorkforceAdminTools.Read(context.Arguments, "tradeId"), cancellationToken);

        if (!scope.Covers(trade?.TeamId))
        {
            return false;
        }

        // Accepting a trade that is offered to anyone also names who takes the shift.
        var namesTaker = string.IsNullOrEmpty(trade.TargetWorkerId) &&
            string.Equals(WorkforceAdminTools.Read(context.Arguments, "decision"), "Accept", StringComparison.OrdinalIgnoreCase);

        return !namesTaker || await NamesOwnWorkerAsync(context, context.Arguments, cancellationToken);
    }
}
