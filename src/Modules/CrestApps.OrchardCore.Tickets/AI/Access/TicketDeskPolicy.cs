using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.AI.Access;

/// <summary>
/// Checks the permissions of the desk a call works on, which can be granted for one desk: to open a ticket on it, or to
/// view all of its tickets. Reading the list of desks, statuses and priorities needs access to any desk.
/// </summary>
internal sealed class TicketDeskPolicy : AIToolPermissionPolicy
{
    private readonly ITicketAccessService _access;
    private readonly ICatalog<TicketDesk> _desks;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketDeskPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="access">The service that tells which desks' tickets a user may view.</param>
    /// <param name="desks">The desks.</param>
    public TicketDeskPolicy(
        IAuthorizationService authorizationService,
        ITicketAccessService access,
        ICatalog<TicketDesk> desks)
        : base(authorizationService)
    {
        _access = access;
        _desks = desks;
    }

    /// <inheritdoc/>
    public override Permission Permission => TicketsPermissions.ReplyToTickets;

    /// <summary>
    /// Determines whether a user may pick the tool: they may view tickets of at least one desk, or open tickets on one.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        if ((await _access.GetViewScopesAsync(user)).Count > 0)
        {
            return true;
        }

        foreach (var desk in await _desks.GetAllAsync())
        {
            if (await AuthorizationService.AuthorizeAsync(user, TicketsPermissions.ForDesk(TicketOperation.Reply, desk)))
            {
                return true;
            }
        }

        return false;
    }

    /// <inheritdoc/>
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        switch (context.ToolName)
        {
            case ListTicketOptionsTool.TheName:
                return await CanOfferAsync(context.User)
                    ? AIToolAccessDecision.Allow()
                    : AIToolAccessDecision.Refuse();

            case CreateTicketTool.TheName:
                return await MayAsync(context, TicketOperation.Reply, cancellationToken)
                    ? AIToolAccessDecision.Allow()
                    : AIToolAccessDecision.Refuse("The current user may open no ticket on that desk. Use listTicketOptions to find the desks.");

            case SearchTicketsTool.TheName:
                return await MaySearchAsync(context, cancellationToken)
                    ? AIToolAccessDecision.Allow()
                    : AIToolAccessDecision.Refuse("The current user may not search these tickets. Give deskId with a desk whose tickets they may all view, or with a desk they work on and assignee 'me' for the tickets assigned to them, or with a desk they work on and teamId for those of a team they are in.");

            default:
                throw new NotSupportedException($"The policy does not know what the tool '{context.ToolName}' does with a desk.");
        }
    }

    // The search covers every ticket of every desk unless the call narrows it to the caller's own or to one desk.
    private async Task<bool> MaySearchAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (await AuthorizationService.AuthorizeAsync(context.User, TicketsPermissions.ViewAllTickets))
        {
            return true;
        }

        if (!string.Equals(Read(context, "assignee"), TicketAssignees.Me, StringComparison.OrdinalIgnoreCase))
        {
            return await MayAsync(context, TicketOperation.ViewAll, cancellationToken) ||
                await MaySearchTeamAsync(context, cancellationToken);
        }

        // A ticket can still be assigned to somebody who may not view its desk any more.
        var scopes = await _access.GetViewScopesAsync(context.User, cancellationToken);

        return Read(context, "deskId") is { } deskId
            ? scopes.ContainsKey(deskId)
            : scopes.Count > 0 && (await _desks.GetAllAsync(cancellationToken)).All(desk => scopes.ContainsKey(desk.ItemId));
    }

    // The tickets of one of the caller's teams, on the desk named, or on every desk when they may view them on each.
    private async Task<bool> MaySearchTeamAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (Read(context, "teamId") is not { } teamId ||
            await _access.ApplyScopeAsync(context.User, new TicketQuery(), cancellationToken) is not { } scope ||
            !scope.TeamIds.Contains(teamId, StringComparer.Ordinal))
        {
            return false;
        }

        bool MayViewTeams(string deskId)
            => scope.AllDeskIds.Contains(deskId, StringComparer.Ordinal) || scope.TeamDeskIds.Contains(deskId, StringComparer.Ordinal);

        return Read(context, "deskId") is { } given
            ? MayViewTeams(given)
            : (await _desks.GetAllAsync(cancellationToken)).All(desk => MayViewTeams(desk.ItemId));
    }

    private async Task<bool> MayAsync(AIToolAccessContext context, TicketOperation operation, CancellationToken cancellationToken)
    {
        return Read(context, "deskId") is { } deskId &&
            await _desks.FindByIdAsync(deskId, cancellationToken) is { } desk &&
            await AuthorizationService.AuthorizeAsync(context.User, TicketsPermissions.ForDesk(operation, desk));
    }

    private static string Read(AIToolAccessContext context, string argument)
    {
        return TicketToolArguments.Text(context.Arguments, argument);
    }
}
