using CrestApps.OrchardCore.Tickets;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Localization;
using OrchardCore.Admin;
using OrchardCore.DisplayManagement.Notify;

namespace CrestApps.OrchardCore.KnowledgeBase.Lifecycle;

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
