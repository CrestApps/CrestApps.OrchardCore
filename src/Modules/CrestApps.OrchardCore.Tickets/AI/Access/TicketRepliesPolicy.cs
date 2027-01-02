using System.Security.Claims;
using CrestApps.Core.AI.Tooling;
using CrestApps.OrchardCore.AI.Access;
using CrestApps.OrchardCore.AI.Core;
using CrestApps.OrchardCore.Tickets.AI.Batches;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Security.Permissions;

namespace CrestApps.OrchardCore.Tickets.AI.Access;

/// <summary>
/// Hands the tools that prepare and send a list of replies the tickets of the list the caller may reply on, with the same
/// checks <see cref="TicketPolicy"/> makes for one reply. A call that names no ticket of theirs is refused.
/// </summary>
internal sealed class TicketRepliesPolicy : AIToolPermissionPolicy
{
    private readonly ITicketAccessService _access;
    private readonly ITicketService _tickets;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketRepliesPolicy"/> class.
    /// </summary>
    /// <param name="authorizationService">The authorization service.</param>
    /// <param name="access">The service that tells what a user may do with a ticket.</param>
    /// <param name="tickets">The ticket service.</param>
    public TicketRepliesPolicy(
        IAuthorizationService authorizationService,
        ITicketAccessService access,
        ITicketService tickets)
        : base(authorizationService)
    {
        _access = access;
        _tickets = tickets;
    }

    /// <inheritdoc/>
    public override Permission Permission => TicketsPermissions.ReplyToTickets;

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
    public override async ValueTask<AIToolAccessDecision> AuthorizeAsync(AIToolAccessContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        var replies = await ReadAsync(context, cancellationToken);

        // The tool says what is wrong with a list it can't read, or a token that doesn't work; neither names a ticket.
        if (replies is null)
        {
            return await CanOfferAsync(context.User)
                ? AIToolAccessDecision.Allow(new TicketReplyTargets(new Dictionary<string, ContentItem>()))
                : AIToolAccessDecision.Refuse();
        }

        var tickets = new Dictionary<string, ContentItem>(StringComparer.OrdinalIgnoreCase);

        // A ticket named twice needs what either of its lines needs, whichever of them the tool keeps.
        foreach (var (key, setsStatus) in replies
            .GroupBy(reply => reply.Ticket, StringComparer.OrdinalIgnoreCase)
            .Select(group => (group.Key, group.Any(reply => reply.SetsStatus))))
        {
            if (await TicketAITool.FindAsync(_tickets, key) is { } ticket &&
                await _access.CanAsync(context.User, ticket, TicketOperation.ViewAssigned, cancellationToken) &&
                await _access.CanAsync(context.User, ticket, TicketOperation.Reply, cancellationToken) &&
                (!setsStatus || await _access.CanAsync(context.User, ticket, TicketOperation.Edit, cancellationToken)))
            {
                tickets[key] = ticket;
            }
        }

        return tickets.Count > 0
            ? AIToolAccessDecision.Allow(new TicketReplyTargets(tickets))
            : AIToolAccessDecision.Refuse("The current user has no ticket of this list that they may reply on. Use searchTickets to find the right ones.");
    }

    private static async Task<IReadOnlyList<(string Ticket, bool SetsStatus)>> ReadAsync(AIToolAccessContext context, CancellationToken cancellationToken)
    {
        if (context.ToolName == PrepareTicketRepliesTool.TheName)
        {
            return TicketReplyRequest.Read(context.Arguments) is { Count: > 0 and <= TicketReplyBatch.MaxLines } requests
                ? [.. requests.Select(request => (request.Ticket, request.StatusId is not null))]
                : null;
        }

        var batch = await AIActionPreviews.ReadPreparedAsync<TicketReplyBatch>(context.Arguments.Services, TicketReplyBatch.Purpose, AIModuleTools.ReadString(context.Arguments, "previewToken"), cancellationToken);

        return batch is null
            ? null
            : [.. batch.Lines.Select(line => (line.TicketId, line.StatusId is not null))];
    }
}
