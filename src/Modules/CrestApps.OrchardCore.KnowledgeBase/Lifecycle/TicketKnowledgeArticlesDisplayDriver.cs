using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets;
using CrestApps.OrchardCore.Tickets.Models;
using Microsoft.AspNetCore.Authorization;
using OrchardCore.ContentManagement;
using OrchardCore.ContentManagement.Display.ContentDisplay;
using OrchardCore.ContentManagement.Display.Models;
using OrchardCore.Contents;
using OrchardCore.DisplayManagement.Views;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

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

            var ids = (await _links.GetLinksAsync(new RecordRef(TicketsConstants.RecordKind, part.ContentItem.ContentItemId), user))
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
