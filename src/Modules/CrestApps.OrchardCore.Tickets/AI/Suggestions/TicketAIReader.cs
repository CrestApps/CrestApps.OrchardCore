using System.Security.Claims;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Core.AI;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using CrestApps.OrchardCore.Tickets.Portal;
using Microsoft.Extensions.DependencyInjection;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.Tickets.AI.Suggestions;

/// <summary>
/// Reads a ticket for an AI suggestion, as the user who asks: the ticket only when they may see it, and who they are to
/// it (an agent who reads internal notes, or a customer of its account), from the ticket's page and from the AI tools
/// alike. A request the site makes (<see cref="AISuggestionContext.CheckAccess"/> off, such as a workflow's) reads the
/// ticket with <see cref="FindAsync(AISuggestionContext, TicketOperation, CancellationToken)"/> whole, as an agent.
/// </summary>
public sealed class TicketAIReader
{
    private const int MessagesRead = 100;

    private readonly ITicketService _tickets;
    private readonly ITicketAccessService _access;
    private readonly ITimelineService _timeline;
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="TicketAIReader"/> class.
    /// </summary>
    public TicketAIReader(ITicketService tickets, ITicketAccessService access, ITimelineService timeline, IServiceProvider services)
    {
        _tickets = tickets;
        _access = access;
        _timeline = timeline;
        _services = services;
    }

    /// <summary>
    /// Finds the ticket of a suggestion request, by id or number: one the user may do something with, or any ticket when
    /// the request does not check access (an AI tool's).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="operation">What the user wants to do, when access is checked.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The ticket, or <see langword="null"/>.</returns>
    public async Task<ContentItem> FindAsync(AISuggestionContext context, TicketOperation operation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.CheckAccess)
        {
            return await FindAsync(context.SubjectId, context.User, operation, cancellationToken);
        }

        return string.IsNullOrWhiteSpace(context.SubjectId) || context.User?.Identity?.IsAuthenticated != true
            ? null
            : await _tickets.GetAsync(context.SubjectId) ?? await _tickets.FindByNumberAsync(context.SubjectId);
    }

    /// <summary>
    /// Gets who the user of a suggestion request is to a ticket: as <see cref="ViewerAsync(ClaimsPrincipal, ContentItem, CancellationToken)"/>
    /// when access is checked, and otherwise an agent, who reads the whole ticket.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="ticket">The ticket.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The viewer.</returns>
    public Task<TicketAIViewer> ViewerAsync(AISuggestionContext context, ContentItem ticket, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.CheckAccess
            ? ViewerAsync(context.User, ticket, cancellationToken)
            : Task.FromResult(new TicketAIViewer
            {
                UserId = context.User?.FindFirstValue(ClaimTypes.NameIdentifier),
                SeesInternal = true,
                AccountIds = null,
            });
    }

    /// <summary>
    /// Finds a ticket the user may do something with, by id or number.
    /// </summary>
    /// <param name="idOrNumber">The ticket's id or number.</param>
    /// <param name="user">The user.</param>
    /// <param name="operation">What they want to do.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The ticket, or <see langword="null"/>.</returns>
    public async Task<ContentItem> FindAsync(string idOrNumber, ClaimsPrincipal user, TicketOperation operation, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(idOrNumber) || user?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var ticket = await _tickets.GetAsync(idOrNumber) ?? await _tickets.FindByNumberAsync(idOrNumber);

        if (ticket is null)
        {
            return null;
        }

        if (await _access.CanAsync(user, ticket, operation, cancellationToken))
        {
            return ticket;
        }

        // A customer reads their own requests, or their account's, through the portal's rule.
        return operation == TicketOperation.ViewAssigned
            && _services.GetService<TicketPortalAccess>() is { } portal
            && await portal.GetViewerAsync(user, cancellationToken) is { } viewer
            && await portal.CanSeeAsync(viewer, ticket, cancellationToken)
                ? ticket
                : null;
    }

    /// <summary>
    /// Gets who the user is to a ticket they may see.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <param name="ticket">The ticket.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The viewer.</returns>
    public async Task<TicketAIViewer> ViewerAsync(ClaimsPrincipal user, ContentItem ticket, CancellationToken cancellationToken = default)
    {
        var agent = await _access.CanAsync(user, ticket, TicketOperation.Note, cancellationToken);
        var accountId = ticket.GetOrCreate<TicketPart>().AccountId;

        return new TicketAIViewer
        {
            UserId = user.FindFirstValue(ClaimTypes.NameIdentifier),
            SeesInternal = agent,

            // An agent's other records were checked one by one; a customer sees their ticket's account only.
            AccountIds = agent ? null : string.IsNullOrEmpty(accountId) ? [] : [accountId],
        };
    }

    /// <summary>
    /// Reads a ticket and its replies and notes, oldest first. Who may read what is decided by
    /// <see cref="TicketAIComposer"/>.
    /// </summary>
    /// <param name="ticket">The ticket.</param>
    /// <param name="statusName">The name of its status.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The ticket as a suggestion reads it.</returns>
    public async Task<TicketAITicket> ReadAsync(ContentItem ticket, string statusName = null, CancellationToken cancellationToken = default)
    {
        var part = ticket.GetOrCreate<TicketPart>();
        var page = await _timeline.ListAsync(new TimelineQuery
        {
            Subject = new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId),
            Kinds = [TicketsConstants.EntryKinds.Reply, TicketsConstants.EntryKinds.Note],
            IncludeInternal = true,
            Take = MessagesRead,
        }, cancellationToken);

        return new TicketAITicket
        {
            Id = ticket.ContentItemId,
            Number = part.Number,
            AccountId = part.AccountId,
            Subject = ticket.DisplayText,
            Channel = part.Channel,
            Status = statusName ?? part.StatusCategory.ToString(),
            Thread = [.. page.Entries
                .Where(entry => !string.IsNullOrWhiteSpace(entry.Body))
                .Select(entry => new TicketAIMessage
                {
                    Author = entry.AuthorName,
                    Internal = entry.Kind == TicketsConstants.EntryKinds.Note || entry.Visibility == TimelineVisibility.Internal,
                    FromCustomer = !part.Requester.IsEmpty && entry.Author.Kind == part.Requester.Kind && entry.Author.Id == part.Requester.Id
                        || entry.Author.IsEmpty && !string.IsNullOrEmpty(entry.AuthorName) && entry.AuthorName == part.RequesterContact?.Name,
                    SentUtc = entry.CreatedUtc,
                    Text = entry.Body.Trim(),
                })
                .OrderBy(message => message.SentUtc)],
        };
    }
}
