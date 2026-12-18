using OrchardCore.Security.Permissions;
using System.Security.Claims;
using System.Text.Json.Serialization;
using CrestApps.OrchardCore.Accounts.Models;
using CrestApps.OrchardCore.AI.Suggestions.Models;
using CrestApps.OrchardCore.AI.Suggestions.Services;
using CrestApps.OrchardCore.KnowledgeBase.Lifecycle;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Core.AI;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using CrestApps.OrchardCore.Timeline.Models;
using CrestApps.OrchardCore.Timeline.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using OrchardCore.ContentManagement;
using OrchardCore.Contents;
using OrchardCore.Localization;

namespace CrestApps.OrchardCore.KnowledgeBase.AI.Suggestions;

/// <summary>
/// Article from a ticket: a knowledge article drafted from a solved ticket's public thread, for an agent who may see the
/// ticket and write articles. Accepting it writes the draft article (linked to the ticket) and opens its editor; a
/// person publishes it.
/// </summary>
public sealed class KnowledgeArticleFromTicketKind : AISuggestionKindBase
{
    /// <summary>The kind's name.</summary>
    public const string KindName = "ArticleFromTicket";

    private const int MessagesRead = 100;

    private static readonly LocalizationSource _displayName = LocalizationSource.Create<KnowledgeArticleFromTicketKind>("Article from this ticket");

    private readonly ITicketService _tickets;
    private readonly ITicketAccessService _access;
    private readonly ITimelineService _timeline;
    private readonly IContentManager _contentManager;
    private readonly IAuthorizationService _authorizationService;
    private readonly IAISuggestionService _suggestions;
    private readonly IServiceProvider _services;

    internal readonly IStringLocalizer S;

    /// <summary>
    /// Initializes a new instance of the <see cref="KnowledgeArticleFromTicketKind"/> class.
    /// </summary>
    public KnowledgeArticleFromTicketKind(
        ITicketService tickets,
        ITicketAccessService access,
        ITimelineService timeline,
        IContentManager contentManager,
        IAuthorizationService authorizationService,
        IAISuggestionService suggestions,
        IServiceProvider services,
        IStringLocalizer<KnowledgeArticleFromTicketKind> stringLocalizer)
    {
        _tickets = tickets;
        _access = access;
        _timeline = timeline;
        _contentManager = contentManager;
        _authorizationService = authorizationService;
        _suggestions = suggestions;
        _services = services;
        S = stringLocalizer;
    }

    /// <inheritdoc/>
    public override string Name => KindName;

    /// <inheritdoc/>
    [JsonIgnore]
    public override LocalizationSource DisplayName => _displayName;

    /// <inheritdoc/>
    public override string SubjectKind => TicketsConstants.RecordKind;

    /// <inheritdoc/>
    public override string ToolDescription => "Drafts a knowledge article from a solved ticket (id), from its public thread, without names or e-mail addresses. Nothing is published: the user reviews the draft.";

    /// <inheritdoc/>
    public override Permission ToolPermission => TicketsPermissions.ViewAssignedTickets;

    /// <inheritdoc/>
    public override async Task<bool> CanSuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        return !string.IsNullOrEmpty(context.SubjectId)
            && context.User?.Identity?.IsAuthenticated == true
            && await _tickets.GetAsync(context.SubjectId) is { } ticket
            && await _access.CanAsync(context.User, ticket, TicketOperation.ViewAssigned, cancellationToken)
            && await _authorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContent, await _contentManager.NewAsync(KnowledgeBaseConstants.ArticleType));
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionResult> SuggestAsync(AISuggestionContext context, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(context);

        // A request the site makes (CheckAccess off) checks no one's rights; the ticket must still be solved.
        if (string.IsNullOrEmpty(context.SubjectId)
            || context.User?.Identity?.IsAuthenticated != true
            || await _tickets.GetAsync(context.SubjectId) is not { } ticket
            || context.CheckAccess && !await _access.CanAsync(context.User, ticket, TicketOperation.ViewAssigned, cancellationToken)
            || context.CheckAccess && !await _authorizationService.AuthorizeAsync(context.User, CommonPermissions.EditContent, await _contentManager.NewAsync(KnowledgeBaseConstants.ArticleType)))
        {
            return AISuggestionResult.Fail(S["The ticket doesn't exist, or you may not see it or write articles."]);
        }

        var part = ticket.GetOrCreate<TicketPart>();

        if (part.StatusCategory is not (TicketStatusCategory.Solved or TicketStatusCategory.Closed))
        {
            return AISuggestionResult.Fail(S["Solve the ticket first: an article is written from a solved ticket."]);
        }

        var thread = await PublicThreadAsync(ticket, part, cancellationToken);

        if (!thread.Any(message => !message.FromCustomer))
        {
            return AISuggestionResult.Fail(S["The ticket has no public reply to write an article from."]);
        }

        var (accountName, domains) = await AccountAsync(part.AccountId);
        var removed = KnowledgeArticleComposer.RemovedTerms(thread, part.RequesterContact?.Name, accountName, domains);
        var confirmed = KnowledgeArticleComposer.CustomerConfirmed(thread);
        var request = new AISuggestionRequest
        {
            Kind = KindName,
            Subject = new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId),
            UserId = context.User.FindFirstValue(ClaimTypes.NameIdentifier),
            TemplateId = KnowledgeArticleComposer.Template,
            Input = KnowledgeArticleComposer.Input(ticket.DisplayText, thread, removed),
            RemovedTermReplacement = KnowledgeArticleComposer.Replacement,
            Read = answer => KnowledgeArticleComposer.Read(answer, confirmed, S["The customer has not confirmed the fix yet."], S["The answer had no article in it."]),
        };

        foreach (var term in removed)
        {
            request.RemovedTerms.Add(term);
        }

        return await _suggestions.SuggestAsync(request, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<AISuggestionApplyResult> AcceptAsync(AISuggestion suggestion, ClaimsPrincipal user, string text, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(suggestion);

        if (_services.GetService<KnowledgeArticleDrafts>() is not { } drafts)
        {
            return AISuggestionApplyResult.Fail(S["Turn on 'Knowledge Article Lifecycle' to write articles from tickets."]);
        }

        var result = suggestion.Result;
        var draft = new KnowledgeArticleDraftText(
            AISuggestionGuards.String(result, "title"),
            AISuggestionGuards.String(result, "summary"),
            string.IsNullOrWhiteSpace(text) ? AISuggestionGuards.String(result, "body") : text);

        // The drafts service checks again that the agent may see the ticket and write articles.
        if (await drafts.CreateFromTicketAsync(suggestion.Subject.Id, user, draft, cancellationToken) is not { } article)
        {
            return AISuggestionApplyResult.Fail(S["The ticket doesn't exist, or you may not see it or write articles."]);
        }

        return new AISuggestionApplyResult
        {
            Result = new System.Text.Json.Nodes.JsonObject { ["articleId"] = article.ContentItemId },
            Route = new Dictionary<string, object>
            {
                ["area"] = "OrchardCore.Contents",
                ["controller"] = "Admin",
                ["action"] = "Edit",
                ["contentItemId"] = article.ContentItemId,
            },
        };
    }

    /// <inheritdoc/>
    public override IDictionary<string, object> GetSubjectRoute(RecordRef subject)
        => new Dictionary<string, object>
        {
            ["area"] = TicketsConstants.Features.Tickets,
            ["controller"] = "Tickets",
            ["action"] = "Display",
            ["id"] = subject.Id,
        };

    private async Task<List<TicketAIMessage>> PublicThreadAsync(ContentItem ticket, TicketPart part, CancellationToken cancellationToken)
    {
        var page = await _timeline.ListAsync(new TimelineQuery
        {
            Subject = new RecordRef(TicketsConstants.RecordKind, ticket.ContentItemId),
            Kinds = [TicketsConstants.EntryKinds.Reply],
            IncludeInternal = false,
            Take = MessagesRead,
        }, cancellationToken);

        return [.. page.Entries
            .Where(entry => entry.Visibility != TimelineVisibility.Internal && !string.IsNullOrWhiteSpace(entry.Body))
            .Select(entry => new TicketAIMessage
            {
                Author = entry.AuthorName,
                FromCustomer = !part.Requester.IsEmpty && entry.Author.Kind == part.Requester.Kind && entry.Author.Id == part.Requester.Id
                    || entry.Author.IsEmpty && !string.IsNullOrEmpty(entry.AuthorName) && entry.AuthorName == part.RequesterContact?.Name,
                SentUtc = entry.CreatedUtc,
                Text = entry.Body.Trim(),
            })
            .OrderBy(message => message.SentUtc)];
    }

    private async Task<(string Name, IReadOnlyList<string> Domains)> AccountAsync(string accountId)
    {
        if (string.IsNullOrEmpty(accountId) || await _contentManager.GetAsync(accountId, VersionOptions.Published) is not { } account)
        {
            return (null, []);
        }

        return (account.DisplayText, account.TryGet<AccountEmailDomainsPart>(out var part) ? part.Domains ?? [] : []);
    }
}
