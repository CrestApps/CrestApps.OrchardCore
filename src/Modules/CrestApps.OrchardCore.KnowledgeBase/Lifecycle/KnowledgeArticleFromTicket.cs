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
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using OrchardCore.Admin;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement.Notify;
using OrchardCore.DisplayManagement.Views;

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

/// <summary>
/// The text of a draft article written from a ticket.
/// </summary>
/// <param name="Title">The title.</param>
/// <param name="Summary">The summary.</param>
/// <param name="Body">The body, as Markdown.</param>
public sealed record KnowledgeArticleDraftText(string Title, string Summary, string Body);

/// <summary>
/// Creates an article from a ticket.
/// </summary>
[Admin]
[global::OrchardCore.Modules.Feature(KnowledgeLifecycleConstants.Feature)]
[global::OrchardCore.Modules.RequireFeatures(TicketsConstants.Features.Tickets)]
public sealed class KnowledgeArticleFromTicketController : Controller
{
    private readonly KnowledgeArticleDrafts _drafts;
    private readonly INotifier _notifier;

    internal readonly IHtmlLocalizer H;

    public KnowledgeArticleFromTicketController(KnowledgeArticleDrafts drafts, INotifier notifier, IHtmlLocalizer<KnowledgeArticleFromTicketController> htmlLocalizer)
    {
        _drafts = drafts;
        _notifier = notifier;
        H = htmlLocalizer;
    }

    /// <summary>
    /// Writes the draft article of a ticket and opens it.
    /// </summary>
    /// <param name="id">The ticket.</param>
    /// <returns>The article's editor.</returns>
    [HttpPost]
    [Admin("ticket/{id}/knowledge-article", "KnowledgeArticleFromTicket")]
    public async Task<IActionResult> Create(string id)
    {
        var article = await _drafts.CreateFromTicketAsync(id, User, HttpContext.RequestAborted);

        if (article is null)
        {
            return Forbid();
        }

        await _notifier.SuccessAsync(H["A draft article was written from the ticket and linked to it. Review it, then publish it."]);

        return RedirectToAction("Edit", "Admin", new { area = "OrchardCore.Contents", contentItemId = article.ContentItemId });
    }
}

/// <summary>
/// The Knowledge panel of a ticket's page: the articles that document it and Create Article.
/// </summary>
internal sealed class TicketKnowledgeArticlesDisplayDriver : ContentPartDisplayDriver<TicketPart>
{
    private readonly IRecordLinkService _links;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly Microsoft.AspNetCore.Http.IHttpContextAccessor _httpContextAccessor;

    public TicketKnowledgeArticlesDisplayDriver(IRecordLinkService links, IContentManager contentManager, IAuthorizationService authorizationService, Microsoft.AspNetCore.Http.IHttpContextAccessor httpContextAccessor)
    {
        _links = links;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _httpContextAccessor = httpContextAccessor;
    }

    public override IDisplayResult Display(TicketPart part, BuildPartDisplayContext context)
    {
        if (context.DisplayType != TicketsConstants.DisplayTypes.DetailAdmin || _httpContextAccessor.HttpContext?.User is not { } user)
        {
            return null;
        }

        return Initialize<TicketKnowledgeArticlesViewModel>("TicketPart_Knowledge", async model =>
        {
            model.TicketId = part.ContentItem.ContentItemId;
            model.CanCreate = await _authorizationService.AuthorizeAsync(user, CommonPermissions.EditContent, await _contentManager.NewAsync(KnowledgeBaseConstants.ArticleType));

            var ids = (await _links.ListAsync(new RecordRef(TicketsConstants.RecordKind, part.ContentItem.ContentItemId), user))
                .Where(link => link.Kind == KnowledgeLifecycleConstants.DocumentedBy && link.Record.Kind == RecordKinds.ContentItem)
                .Select(link => link.Record.Id)
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            foreach (var article in ids.Length == 0 ? [] : await _contentManager.GetAsync(ids, VersionOptions.Latest))
            {
                model.Articles.Add((article.ContentItemId, article.DisplayText));
            }
        }).Location(TicketsConstants.DisplayTypes.DetailAdmin, "Sidebar:40");
    }
}

/// <summary>
/// The Knowledge panel of a ticket.
/// </summary>
public class TicketKnowledgeArticlesViewModel
{
    [BindNever]
    public string TicketId { get; set; }

    [BindNever]
    public bool CanCreate { get; set; }

    [BindNever]
    public List<(string Id, string Title)> Articles { get; set; } = [];
}
