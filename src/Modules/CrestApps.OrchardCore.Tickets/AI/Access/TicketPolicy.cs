using System.Security.Claims;
using CrestApps.Core.AI.Extensions;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.AI.Access;

/// <summary>
/// Checks what the ticket page checks on the ticket a call names: the caller may view it, and may reply, add notes, edit
/// or assign it when the call does that. Every ticket permission can be granted for one desk.
/// </summary>
internal sealed class TicketPolicy : AIToolRecordPolicy<ContentItem>
{
    private readonly ITicketAccessService _access;
    private readonly ITicketService _tickets;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="access">The service that tells what a user may do with a ticket.</param>
    /// <param name="tickets">The ticket service.</param>
    public TicketPolicy(
        IAuthorizationService authorizationService,
        ITicketAccessService access,
        ITicketService tickets)
        : base(authorizationService)
    {
        _access = access;
        _tickets = tickets;
    }

    /// <inheritdoc/>
    public override Permission Permission => TicketsPermissions.ViewAssignedTickets;

    /// <summary>
    /// Determines whether a user may pick the tool: they may view tickets of at least one desk.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><see langword="true"/> when the user may pick the tool.</returns>
    public override async Task<bool> CanOfferAsync(ClaimsPrincipal user)
    {
        return (await _access.GetViewScopesAsync(user)).Count > 0;
    }

    /// <inheritdoc/>
    protected override async ValueTask<ContentItem> FindAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        return Read(context, "ticket") is { } id
            ? await _tickets.GetAsync(id) ?? await _tickets.FindByNumberAsync(id)
            : null;
    }

    /// <inheritdoc/>
    protected override async Task<bool> IsAuthorizedAsync(AIToolAccessContext context, ContentItem record)
    {
        foreach (var operation in GetOperations(context))
        {
            if (!await _access.CanAsync(context.User, record, operation))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        return Read(context, "ticket") is { } id
            ? $"The current user has no ticket with the ID or number '{id}' that they may do this with. Use searchTickets to find the right one."
            : "The ticket argument is required.";
    }

    // What the call does to the ticket. Viewing it is part of every operation.
    private static List<TicketOperation> GetOperations(AIToolAccessContext context)
    {
        var operations = new List<TicketOperation> { TicketOperation.ViewAssigned };

        if (context.ToolName == AddTicketReplyTool.TheName)
        {
            // Read as the tool reads it, so the permission checked is for what the call does. The tool adds nothing when
            // it can't read the value, and says so to anyone who may view the ticket.
            if (!AIModuleTools.TryReadBool(context.Arguments, "internal", out var flag))
            {
                return operations;
            }

            var isInternal = flag == true;

            operations.Add(isInternal ? TicketOperation.Note : TicketOperation.Reply);

            if (!isInternal && Read(context, "setStatusId") is not null)
            {
                operations.Add(TicketOperation.Edit);
            }
        }
        else if (context.ToolName == UpdateTicketTool.TheName)
        {
            // A blank category, team or assignee clears it, so it counts too.
            if (Read(context, "statusId") is not null || Read(context, "priorityId") is not null || Has(context, "categoryId"))
            {
                operations.Add(TicketOperation.Edit);
            }

            if (Has(context, "teamId") || Has(context, "assigneeId"))
            {
                operations.Add(TicketOperation.Assign);
            }
        }

        return operations;
    }

    private static bool Has(AIToolAccessContext context, string argument)
    {
        return context.Arguments.TryGetFirstString(argument, out _);
    }

    private static string Read(AIToolAccessContext context, string argument)
    {
        return context.Arguments.TryGetFirstString(argument, out var value) && !string.IsNullOrWhiteSpace(value)
            ? value.Trim()
            : null;
    }
}
