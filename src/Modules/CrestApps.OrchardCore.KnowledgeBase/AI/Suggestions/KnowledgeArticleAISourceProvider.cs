using CrestApps.OrchardCore.KnowledgeBase.Services;
using CrestApps.OrchardCore.Parties.Models;
using CrestApps.OrchardCore.Records;
using CrestApps.OrchardCore.Tickets.Models;
using CrestApps.OrchardCore.Tickets.Services;
using OrchardCore.ContentManagement;

namespace CrestApps.OrchardCore.KnowledgeBase.AI.Suggestions;

/// <summary>
/// Offers the published knowledge articles the user may read, and that match the ticket, as sources of a ticket
/// suggestion. For the customer (a draft reply, or a customer asking), only the articles the customer may open: public
/// articles for a guest, those for signed-in readers for a registered requester. For an agent, an article the customer
/// could not open is marked internal, so it is never quoted to them.
/// </summary>
internal sealed class KnowledgeArticleAISourceProvider : ITicketAISourceProvider
{
    private const int TextLength = 2000;

    private readonly KnowledgeArticleSearch _search;
    private readonly IContentManager _contentManager;

    public KnowledgeArticleAISourceProvider(KnowledgeArticleSearch search, IContentManager contentManager)
    {
        _search = search;
        _contentManager = contentManager;
    }

    public async Task<IReadOnlyList<TicketAISource>> FindAsync(TicketAISourceQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.User is null || string.IsNullOrWhiteSpace(query.Text))
        {
            return [];
        }

        var take = Math.Clamp(query.Take, 1, 10);
        var requester = query.Ticket?.GetOrCreate<TicketPart>().Requester ?? default;
        var customerRoles = requester.Kind == PartyKinds.User ? KnowledgeArticleSearch.SignedInReader : KnowledgeArticleSearch.VisitorReader;

        // What the customer may open, among what the user may read.
        var forCustomer = await _search.SuggestAsync(query.User, query.Text, take, customerRoles, cancellationToken);
        var found = query.CustomerFacing ? forCustomer : await _search.SuggestAsync(query.User, query.Text, take, readerRoles: null, cancellationToken);
        var public_ = forCustomer.Select(article => article.ContentItemId).ToHashSet(StringComparer.Ordinal);

        if (found.Count == 0)
        {
            return [];
        }

        var articles = (await _contentManager.GetAsync(found.Select(article => article.ContentItemId)))
            .ToDictionary(article => article.ContentItemId, StringComparer.Ordinal);

        return [.. found
            .Where(index => articles.ContainsKey(index.ContentItemId))
            .Select(index =>
            {
                var body = AI.KnowledgeArticleProjection.GetBody(articles[index.ContentItemId]) ?? string.Empty;

                return new TicketAISource
                {
                    Record = new RecordRef(RecordKinds.ContentItem, index.ContentItemId),
                    Id = index.ContentItemId,
                    Kind = "Article",
                    Visibility = public_.Contains(index.ContentItemId) ? TicketAISourceVisibility.Public : TicketAISourceVisibility.Internal,
                    Title = index.Title,
                    Text = string.Join("\n", new[] { index.Summary, body.Length > TextLength ? body[..TextLength] : body }.Where(text => !string.IsNullOrWhiteSpace(text))),
                };
            })];
    }
}
