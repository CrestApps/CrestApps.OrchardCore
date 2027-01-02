using System.Security.Claims;
using System.Text;
using CrestApps.OrchardCore.KnowledgeBase.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

/// <summary>
/// Writes a draft article from a solved ticket: its subject, what was asked and the last public answer, owned by the
/// agent, linked to the ticket both ways (<see cref="KnowledgeLifecycleConstants.DocumentedBy"/>), and a known error of
/// the ticket when the ticket is a problem with incidents.
/// </summary>
public sealed class KnowledgeArticleDrafts
{
    private readonly ITicketService _tickets;
    private readonly ITicketAccessService _access;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IRecordLinkService _links;
    private readonly IServiceProvider _services;

    /// <summary>
    /// Initializes a new instance of the <see cref="KnowledgeArticleDrafts"/> class.
    /// </summary>
    public KnowledgeArticleDrafts(
        ITicketService tickets,
        ITicketAccessService access,
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        IRecordLinkService links,
        IServiceProvider services)
    {
        _tickets = tickets;
        _access = access;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _links = links;
        _services = services;
    }

    /// <summary>
    /// Writes the draft article of a ticket.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="user">The agent.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The draft, or <see langword="null"/> when the user may not see the ticket or write articles.</returns>
    public Task<ContentItem> CreateFromTicketAsync(string ticketId, ClaimsPrincipal user, CancellationToken cancellationToken = default)
        => CreateFromTicketAsync(ticketId, user, null, cancellationToken);

    /// <summary>
    /// Writes the draft article of a ticket with a title, summary and body the agent confirmed, such as an accepted AI
    /// suggestion.
    /// </summary>
    /// <param name="ticketId">The ticket.</param>
    /// <param name="user">The agent.</param>
    /// <param name="text">The article's text, or <see langword="null"/> for the ticket's subject and thread.</param>
    /// <param name="cancellationToken">A token to cancel the work.</param>
    /// <returns>The draft, or <see langword="null"/> when the user may not see the ticket or write articles.</returns>
    public async Task<ContentItem> CreateFromTicketAsync(string ticketId, ClaimsPrincipal user, KnowledgeArticleDraftText text, CancellationToken cancellationToken = default)
    {
        if (await _tickets.GetAsync(ticketId) is not { } ticket
            || !await _access.CanAsync(user, ticket, TicketOperation.ViewAssigned, cancellationToken))
        {
            return null;
        }

        var article = await _contentManager.NewAsync(KnowledgeBaseConstants.ArticleType);

        if (!await _authorizationService.AuthorizeAsync(user, CommonPermissions.EditContent, article))
        {
            return null;
        }

        var part = ticket.GetOrCreate<TicketPart>();
        var subject = string.IsNullOrWhiteSpace(text?.Title) ? ticket.DisplayText : text.Title.Trim();
        var summary = string.IsNullOrWhiteSpace(text?.Summary) ? subject : text.Summary.Trim();

        article.DisplayText = subject;
        article.Alter<global::OrchardCore.Title.Models.TitlePart>(title => title.Title = subject);
        article.Alter<KnowledgeArticlePart>(articlePart => articlePart.Summary = summary);
        var body = string.IsNullOrWhiteSpace(text?.Body) ? await BodyAsync(ticketId, cancellationToken) : text.Body.Trim();

        article.Alter<global::OrchardCore.Markdown.Models.MarkdownBodyPart>(markdown => markdown.Markdown = body);

        var isProblem = part.Links?.Any(link => link.Kind == TicketLinkKinds.Incident) == true;

        article.Alter<KnowledgeArticleLifecyclePart>(lifecycle =>
        {
            lifecycle.OwnerId = user.FindFirstValue(ClaimTypes.NameIdentifier);
            lifecycle.State = KnowledgeArticleState.Draft;
            lifecycle.KnownError = isProblem;
            lifecycle.KnownErrorTicketId = isProblem ? ticket.ContentItemId : null;
        });

        await _contentManager.CreateAsync(article, VersionOptions.Draft);
        await _links.LinkAsync(new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId), new RecordRef(RecordKinds.ContentItem, article.ContentItemId), KnowledgeLifecycleConstants.DocumentedBy, user, cancellationToken);

        return article;
    }

    // What was asked (the first public message) and the answer (the last public reply from someone else), as Markdown.
    private async Task<string> BodyAsync(string ticketId, CancellationToken cancellationToken)
    {
        if (_services.GetService(typeof(ITimelineService)) is not ITimelineService timeline)
        {
            return string.Empty;
        }

        var entries = (await timeline.ListAsync(new TimelineQuery
        {
            Subject = new RecordRef(TicketsConstants.RecordKind, ticketId),
            IncludeInternal = false,
            Take = 100,
        }, cancellationToken)).Entries
            .Where(entry => entry.Kind == TicketsConstants.EntryKinds.Reply && !string.IsNullOrWhiteSpace(entry.Body))
            .OrderBy(entry => entry.CreatedUtc)
            .ToList();

        var text = new StringBuilder();

        if (entries.FirstOrDefault() is { } asked)
        {
            text.AppendLine("## Problem").AppendLine().AppendLine(asked.Body.Trim()).AppendLine();
        }

        if (entries.Count > 1 && entries[^1] is { } answer)
        {
            text.AppendLine("## Solution").AppendLine().AppendLine(answer.Body.Trim());
        }

        return text.ToString().Trim();
    }
}
