using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.Core.Services;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.AI.Access;

/// <summary>
/// Checks what the ticket page checks on the ticket a call names: the caller may view it, and may reply, add notes, edit,
/// assign or merge it when the call does that. Merging needs the same on the other ticket, moving needs the new desk and
/// linking needs the other record. Every ticket permission can be granted for one desk.
/// </summary>
internal sealed class TicketPolicy : AIToolRecordPolicy<ContentItem>
{
    private readonly ITicketAccessService _access;
    private readonly ITicketService _tickets;
    private readonly ICatalog<TicketDesk> _desks;
    private readonly IRecordDirectory _records;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="access">The service that tells what a user may do with a ticket.</param>
    /// <param name="tickets">The ticket service.</param>
    /// <param name="desks">The desks.</param>
    /// <param name="records">The kinds of record a ticket can be linked to.</param>
    public TicketPolicy(
        IAuthorizationService authorizationService,
        ITicketAccessService access,
        ITicketService tickets,
        ICatalog<TicketDesk> desks,
        IEnumerable<IRecordDirectory> records)
        : base(authorizationService)
    {
        _access = access;
        _tickets = tickets;
        _desks = desks;
        _records = records.FirstOrDefault();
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
        return await TicketAITool.FindAsync(_tickets, Read(context, "ticket"));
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

        return context.ToolName switch
        {
            MergeTicketsTool.TheName => await TicketAITool.FindAsync(_tickets, Read(context, "intoTicket")) is { } into &&
                await _access.CanAsync(context.User, into, TicketOperation.Merge),
            LinkTicketTool.TheName => await MayLinkAsync(context),
            UpdateTicketTool.TheName => await MayMoveAsync(context, record),
            _ => true,
        };
    }

    // A link is only made to a record the caller may see. Removing one needs no such check, as on the ticket page.
    private async Task<bool> MayLinkAsync(AIToolAccessContext context)
    {
        if (AIModuleTools.TryReadBool(context.Arguments, "remove", out var remove) && remove == true)
        {
            return true;
        }

        var target = await LinkTicketTool.ReadRecordAsync(context.Arguments, _tickets);

        return await TicketLinkAccess.CanSeeAsync(context.User, target, _tickets, _access, _records, CancellationToken.None);
    }

    private async Task<bool> MayMoveAsync(AIToolAccessContext context, ContentItem ticket)
    {
        return Read(context, "deskId") is not { } deskId ||
            deskId == ticket.GetOrCreate<TicketPart>().DeskId ||
            (await _desks.FindByIdAsync(deskId) is { } desk &&
                await TicketDeskMoves.MayMoveToAsync(context.User, desk, _access, AuthorizationService, CancellationToken.None));
    }

    /// <inheritdoc/>
    protected override string GetRefusal(AIToolAccessContext context)
    {
        if (Read(context, "ticket") is not { } id)
        {
            return "The ticket argument is required.";
        }

        var refusal = $"The current user has no ticket with the ID or number '{id}' that they may do this with. Use searchTickets to find the right one.";

        // What else may be wrong is the same whether the other record is missing or not theirs, so nothing is given away.
        return context.ToolName switch
        {
            MergeTicketsTool.TheName => refusal + " They must also be allowed to merge the ticket in intoTicket.",
            LinkTicketTool.TheName => refusal + " They must also be allowed to see the record it is linked to, given as Kind:Id.",
            UpdateTicketTool.TheName when Read(context, "deskId") is not null => refusal + " They must also be allowed to edit tickets on the desk it moves to; listTicketOptions has the desks.",
            _ => refusal,
        };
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
            // A blank value clears what is kept, so it counts too.
            if (TicketToolArguments.HasAny(context.Arguments, UpdateTicketTool.EditArguments))
            {
                operations.Add(TicketOperation.Edit);
            }

            if (TicketToolArguments.HasAny(context.Arguments, UpdateTicketTool.AssignArguments))
            {
                operations.Add(TicketOperation.Assign);
            }
        }
        else if (context.ToolName == LinkTicketTool.TheName)
        {
            operations.Add(TicketOperation.Edit);
        }
        else if (context.ToolName == MergeTicketsTool.TheName)
        {
            operations.Add(TicketOperation.Merge);
        }
        else if (context.ToolName == LogTicketTimeTool.TheName)
        {
            operations.Add(TicketOperation.Reply);
        }

        return operations;
    }

    private static string Read(AIToolAccessContext context, string argument)
    {
        return TicketToolArguments.Text(context.Arguments, argument);
    }
}
